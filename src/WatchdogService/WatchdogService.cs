using System;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Timers;

namespace WatchdogService
{
    public sealed class Watchdog : ServiceBase
    {
        private const string ServiceNameConst = "InfoWallpaperWD";
        private const string OverlayProcessName = "InfoWallpaper";

        private Timer _timer;
        private string _overlayPath;
        private int _checkSeconds;

        public Watchdog()
        {
            ServiceName = ServiceNameConst;
            CanHandleSessionChangeEvent = true;
            AutoLog = true;

            _checkSeconds = ReadIntSetting("CheckSeconds", 30);
        }

        protected override void OnStart(string[] args)
        {
            EnablePrivilege("SeIncreaseQuotaPrivilege");
            EnablePrivilege("SeAssignPrimaryTokenPrivilege");

            _overlayPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, OverlayProcessName + ".exe");

            _timer = new Timer(_checkSeconds * 1000.0);
            _timer.Elapsed += (s, e) => EnsureOverlayForActiveSession();
            _timer.AutoReset = true;
            _timer.Start();

            EnsureOverlayForActiveSession();
        }

        protected override void OnStop()
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
                _timer = null;
            }

            KillAllOverlays();
        }

        protected override void OnSessionChange(SessionChangeDescription changeDescription)
        {
            base.OnSessionChange(changeDescription);

            if (changeDescription.Reason == SessionChangeReason.SessionLogon ||
                changeDescription.Reason == SessionChangeReason.SessionUnlock ||
                changeDescription.Reason == SessionChangeReason.RemoteConnect)
            {
                EnsureOverlay(changeDescription.SessionId);
            }
        }

        private void EnsureOverlayForActiveSession()
        {
            var sessionId = NativeMethods.WTSGetActiveConsoleSessionId();
            if (sessionId == 0xFFFFFFFF)
            {
                return;
            }

            EnsureOverlay((int)sessionId);
        }

        private void EnsureOverlay(int sessionId)
        {
            if (!File.Exists(_overlayPath))
            {
                WriteEvent("Overlay not found at: " + _overlayPath, EventLogEntryType.Error);
                return;
            }

            if (IsOverlayRunning(sessionId))
            {
                return;
            }

            StartOverlayInSession(sessionId);
        }

        private bool IsOverlayRunning(int sessionId)
        {
            try
            {
                return Process.GetProcessesByName(OverlayProcessName)
                    .Any(p => p.SessionId == sessionId);
            }
            catch
            {
                return false;
            }
        }

        private void StartOverlayInSession(int sessionId)
        {
            IntPtr userToken = IntPtr.Zero;
            IntPtr primaryToken = IntPtr.Zero;
            IntPtr envBlock = IntPtr.Zero;

            try
            {
                if (!NativeMethods.WTSQueryUserToken((uint)sessionId, out userToken))
                {
                    WriteEvent("WTSQueryUserToken failed for session " + sessionId + ": " + MarshalError(), EventLogEntryType.Warning);
                    return;
                }

                var desiredAccess = NativeMethods.TOKEN_ASSIGN_PRIMARY |
                                    NativeMethods.TOKEN_DUPLICATE |
                                    NativeMethods.TOKEN_QUERY |
                                    NativeMethods.TOKEN_ADJUST_DEFAULT |
                                    NativeMethods.TOKEN_ADJUST_SESSIONID;

                if (!NativeMethods.DuplicateTokenEx(userToken, desiredAccess, IntPtr.Zero, 2, 1, out primaryToken))
                {
                    WriteEvent("DuplicateTokenEx failed: " + MarshalError(), EventLogEntryType.Warning);
                    return;
                }

                if (!NativeMethods.CreateEnvironmentBlock(out envBlock, primaryToken, false))
                {
                    envBlock = IntPtr.Zero;
                }

                var si = new NativeMethods.STARTUPINFO
                {
                    cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.STARTUPINFO)),
                    lpDesktop = "winsta0\\default"
                };

                NativeMethods.PROCESS_INFORMATION pi;

                var cmdLine = "\"" + _overlayPath + "\"";
                var created = NativeMethods.CreateProcessAsUser(
                    primaryToken,
                    null,
                    cmdLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    NativeMethods.CREATE_UNICODE_ENVIRONMENT,
                    envBlock,
                    Path.GetDirectoryName(_overlayPath),
                    ref si,
                    out pi);

                if (!created)
                {
                    WriteEvent("CreateProcessAsUser failed: " + MarshalError(), EventLogEntryType.Warning);
                    return;
                }

                if (pi.hProcess != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(pi.hProcess);
                }
                if (pi.hThread != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(pi.hThread);
                }
            }
            catch (Exception ex)
            {
                WriteEvent("StartOverlayInSession error: " + ex.Message, EventLogEntryType.Error);
            }
            finally
            {
                if (envBlock != IntPtr.Zero)
                {
                    NativeMethods.DestroyEnvironmentBlock(envBlock);
                }
                if (primaryToken != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(primaryToken);
                }
                if (userToken != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(userToken);
                }
            }
        }

        private static string MarshalError()
        {
            return System.Runtime.InteropServices.Marshal.GetLastWin32Error().ToString();
        }

        private static int ReadIntSetting(string key, int defaultValue)
        {
            var value = ConfigurationManager.AppSettings[key];
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : defaultValue;
        }

        private void KillAllOverlays()
        {
            try
            {
                foreach (var process in Process.GetProcessesByName(OverlayProcessName))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private void EnablePrivilege(string name)
        {
            IntPtr tokenHandle;
            if (!NativeMethods.OpenProcessToken(Process.GetCurrentProcess().Handle,
                NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY, out tokenHandle))
            {
                return;
            }

            try
            {
                NativeMethods.LUID luid;
                if (!NativeMethods.LookupPrivilegeValue(null, name, out luid))
                {
                    return;
                }

                var tp = new NativeMethods.TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = NativeMethods.SE_PRIVILEGE_ENABLED
                };

                NativeMethods.AdjustTokenPrivileges(tokenHandle, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                NativeMethods.CloseHandle(tokenHandle);
            }
        }

        private void WriteEvent(string message, EventLogEntryType type)
        {
            try
            {
                EventLog.WriteEntry(ServiceNameConst, message, type);
            }
            catch
            {
            }
        }
    }
}
