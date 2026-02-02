using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;
using DrawingText = System.Drawing.Text;

namespace OverlayApp
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _refreshTimer;
        private readonly DispatcherTimer _wallpaperWatchTimer;
        private readonly int _refreshMinutes;
        private readonly double _baseFontSize;
        private readonly double _minFontSize;
        private readonly double _maxFontSize;
        private readonly double _absoluteMinFontSize;
        private readonly double _windowMargin;
        private readonly double _rightMargin;
        private readonly double _bottomMargin;
        private readonly double _extraWidthPadding;
        private readonly double _shadowPadding;
        private readonly string _logPath;
        private readonly string _wallpaperOutputPath;
        private readonly string _baseWallpaperPathFile;
        private string _lastWallpaperPathSeen;
        private string _baseWallpaperPath;
        private DateTime _lastWallpaperRefreshUtc;
        private DateTime _lastNetworkRefreshUtc;

        public MainWindow()
        {
            InitializeComponent();

            _refreshMinutes = ReadIntSetting("RefreshMinutes", 5);
            _baseFontSize = ReadDoubleSetting("BaseFontSize", 18);
            _minFontSize = ReadDoubleSetting("MinFontSize", 12);
            _maxFontSize = ReadDoubleSetting("MaxFontSize", 28);
            _absoluteMinFontSize = ReadDoubleSetting("AbsoluteMinFontSize", 8);
            _windowMargin = ReadDoubleSetting("WindowMargin", 16);
            _rightMargin = ReadDoubleSetting("RightMargin", _windowMargin);
            _bottomMargin = ReadDoubleSetting("BottomMargin", _windowMargin);
            _extraWidthPadding = ReadDoubleSetting("ExtraWidthPadding", 20);
            _shadowPadding = ReadDoubleSetting("ShadowPadding", 6);
            _wallpaperOutputPath = ReadStringSetting("WallpaperOutputPath", string.Empty);

            _logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoWallpaper", "overlay.log");
            _baseWallpaperPathFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoWallpaper", "base-wallpaper.txt");

            InitializeWallpaperBase();

            _refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(_refreshMinutes)
            };
            _refreshTimer.Tick += (s, e) => RefreshInfo();

            _wallpaperWatchTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _wallpaperWatchTimer.Tick += (s, e) => CheckWallpaperChange();

            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RefreshInfo();
            _refreshTimer.Start();
            _wallpaperWatchTimer.Start();

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;

            Log("Loaded. Screen=" + Screen.PrimaryScreen.Bounds + " WorkArea=" + Screen.PrimaryScreen.WorkingArea);
            Hide();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;

            _refreshTimer.Stop();
            _wallpaperWatchTimer.Stop();
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            RefreshInfo();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.Desktop &&
                e.Category != UserPreferenceCategory.General &&
                e.Category != UserPreferenceCategory.VisualStyle)
            {
                return;
            }

            var now = DateTime.UtcNow;
            if ((now - _lastWallpaperRefreshUtc).TotalSeconds < 2)
            {
                return;
            }

            _lastWallpaperRefreshUtc = now;
            Log("UserPreferenceChanged: " + e.Category);
            RefreshInfo();
        }

        private void OnNetworkAddressChanged(object sender, EventArgs e)
        {
            ThrottleNetworkRefresh("NetworkAddressChanged");
        }

        private void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            ThrottleNetworkRefresh("NetworkAvailabilityChanged");
        }

        private void ThrottleNetworkRefresh(string reason)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastNetworkRefreshUtc).TotalSeconds < 2)
            {
                return;
            }

            _lastNetworkRefreshUtc = now;
            Log(reason);
            Dispatcher.BeginInvoke(new Action(RefreshInfo));
        }

        private void RefreshInfo()
        {
            var machineLine = "Equipo: " + Environment.MachineName;
            var userLine = "Usuario: " + GetUserWithDomain();
            var ipLines = GetLocalIPv4List();
            var rdpStatus = GetRdpStatus();
            var rdpLine = "RDP: " + rdpStatus;

            var lines = new List<string> { machineLine, userLine };
            if (ipLines.Count == 0)
            {
                lines.Add("IP: N/A");
            }
            else
            {
                foreach (var ip in ipLines)
                {
                    lines.Add("IP: " + ip);
                }
            }

            var rdpIndex = lines.Count;
            lines.Add(rdpLine);

            RenderWallpaper(lines.ToArray(), rdpIndex, rdpStatus);
        }

        private static List<string> GetLocalIPv4List()
        {
            var withGateway = new List<string>();
            var withoutGateway = new List<string>();

            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                var props = nic.GetIPProperties();
                var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));

                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }
                    if (IPAddress.IsLoopback(addr.Address))
                    {
                        continue;
                    }
                    if (hasGateway)
                    {
                        withGateway.Add(addr.Address.ToString());
                    }
                    else
                    {
                        withoutGateway.Add(addr.Address.ToString());
                    }
                }
            }

            return withGateway.Concat(withoutGateway)
                .Where(ip => !string.IsNullOrWhiteSpace(ip))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string GetUserWithDomain()
        {
            var user = Environment.UserName;
            var domain = Environment.UserDomainName;

            if (string.IsNullOrWhiteSpace(domain))
            {
                return user;
            }

            if (string.Equals(domain, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(domain, "WORKGROUP", StringComparison.OrdinalIgnoreCase))
            {
                return ".\\" + user;
            }

            return domain + "\\" + user;
        }

        private string GetRdpStatus()
        {
            bool enabled = false;
            bool enabledKnown = false;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
                {
                    if (key != null)
                    {
                        var value = key.GetValue("fDenyTSConnections");
                        if (value != null)
                        {
                            var deny = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                            enabled = deny == 0;
                            enabledKnown = true;
                        }
                    }
                }
            }
            catch
            {
            }

            if (enabledKnown && !enabled)
            {
                return RdpStatusDisabled;
            }

            var serviceRunning = false;
            try
            {
                using (var sc = new ServiceController("TermService"))
                {
                    serviceRunning = sc.Status == ServiceControllerStatus.Running;
                }
            }
            catch
            {
            }

            var port = 3389;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp"))
                {
                    if (key != null)
                    {
                        var value = key.GetValue("PortNumber");
                        if (value != null)
                        {
                            port = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                        }
                    }
                }
            }
            catch
            {
            }

            var portListening = false;
            try
            {
                var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
                portListening = listeners.Any(ep => ep.Port == port);
            }
            catch
            {
            }

            if (enabledKnown && enabled && serviceRunning && portListening)
            {
                return RdpStatusActive;
            }

            return RdpStatusAttention;
        }

        private void RenderWallpaper(string[] lines, int rdpIndex, string rdpStatus)
        {
            try
            {
                var bounds = Screen.PrimaryScreen.Bounds;
                var workArea = Screen.PrimaryScreen.WorkingArea;
                var width = bounds.Width;
                var height = bounds.Height;

                using (var bmp = new Drawing.Bitmap(width, height, DrawingImaging.PixelFormat.Format24bppRgb))
                using (var g = Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = DrawingText.TextRenderingHint.ClearTypeGridFit;

                    DrawWallpaperBase(g, width, height);

                    var fontSize = CalculateWallpaperFontSize(g, height, workArea.Width, workArea.Height, lines);
                    var maxWidth = MeasureMaxLineWidth(g, lines, fontSize);

                    var lineHeight = GetLineHeight(g, fontSize);
                    var spacing = Math.Max(2, lineHeight * 0.15);
                    var totalHeight = lines.Length * lineHeight + (lines.Length - 1) * spacing;

                    var x = workArea.Right - _rightMargin - maxWidth;
                    if (x < workArea.Left + _windowMargin)
                    {
                        x = workArea.Left + _windowMargin;
                    }

                    var y = workArea.Bottom - _bottomMargin - totalHeight;
                    if (y < workArea.Top + _windowMargin)
                    {
                        y = workArea.Top + _windowMargin;
                    }

                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        var color = i == rdpIndex ? GetWallpaperLineColor(rdpStatus) : Drawing.Color.White;
                        DrawShadowedText(g, line, fontSize, x, y, color);
                        y += lineHeight + spacing;
                    }

                    var outputPath = GetWallpaperOutputPath();
                    bmp.Save(outputPath, DrawingImaging.ImageFormat.Bmp);
                    SetWallpaper(outputPath);
                    _lastWallpaperPathSeen = outputPath;
                    Log("Wallpaper updated: " + outputPath);
                }
            }
            catch (Exception ex)
            {
                Log("RenderWallpaper error: " + ex.Message);
            }
        }

        private double CalculateWallpaperFontSize(Drawing.Graphics g, int screenHeight, int workAreaWidth, int workAreaHeight, string[] lines)
        {
            var scale = screenHeight / 1080.0;
            var size = _baseFontSize * scale;
            if (size < _minFontSize)
            {
                size = _minFontSize;
            }
            if (size > _maxFontSize)
            {
                size = _maxFontSize;
            }

            var maxWindowWidth = workAreaWidth - _rightMargin - _windowMargin;
            if (maxWindowWidth < 50)
            {
                maxWindowWidth = Math.Max(10, workAreaWidth - _rightMargin);
            }

            var maxWindowHeight = workAreaHeight - _bottomMargin - _windowMargin;
            if (maxWindowHeight < 50)
            {
                maxWindowHeight = Math.Max(10, workAreaHeight - _bottomMargin);
            }

            var guard = 0;
            while (guard < 80 && size > _absoluteMinFontSize + 0.1)
            {
                var widthOk = MeasureMaxLineWidth(g, lines, size) <= maxWindowWidth;
                var lineHeight = GetLineHeight(g, size);
                var spacing = Math.Max(2, lineHeight * 0.15);
                var totalHeight = lines.Length * lineHeight + (lines.Length - 1) * spacing;
                var heightOk = totalHeight <= maxWindowHeight;

                if (widthOk && heightOk)
                {
                    break;
                }

                size -= 0.5;
                guard++;
            }

            return Math.Max(_absoluteMinFontSize, size);
        }

        private double MeasureMaxLineWidth(Drawing.Graphics g, string[] lines, double fontSize)
        {
            double max = 0;
            foreach (var line in lines)
            {
                var width = MeasureStringWidth(g, line, fontSize);
                if (width > max)
                {
                    max = width;
                }
            }

            return max;
        }

        private double GetLineHeight(Drawing.Graphics g, double fontSize)
        {
            using (var font = new Drawing.Font("Segoe UI", (float)fontSize, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Point))
            {
                return font.GetHeight(g);
            }
        }

        private double MeasureStringWidth(Drawing.Graphics g, string text, double fontSize)
        {
            using (var font = new Drawing.Font("Segoe UI", (float)fontSize, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Point))
            {
                var size = g.MeasureString(text, font, int.MaxValue, Drawing.StringFormat.GenericTypographic);
                return size.Width + _extraWidthPadding + _shadowPadding;
            }
        }

        private void DrawShadowedText(Drawing.Graphics g, string text, double fontSize, double x, double y, Drawing.Color color)
        {
            using (var font = new Drawing.Font("Segoe UI", (float)fontSize, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Point))
            using (var shadowBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(180, 0, 0, 0)))
            using (var textBrush = new Drawing.SolidBrush(color))
            {
                var shadowOffset = 1.5f;
                g.DrawString(text, font, shadowBrush, (float)x + shadowOffset, (float)y + shadowOffset, Drawing.StringFormat.GenericTypographic);
                g.DrawString(text, font, textBrush, (float)x, (float)y, Drawing.StringFormat.GenericTypographic);
            }
        }

        private Drawing.Color GetWallpaperLineColor(string status)
        {
            if (string.Equals(status, RdpStatusActive, StringComparison.OrdinalIgnoreCase))
            {
                return Drawing.Color.LimeGreen;
            }
            if (string.Equals(status, RdpStatusAttention, StringComparison.OrdinalIgnoreCase))
            {
                return Drawing.Color.FromArgb(255, 140, 0);
            }
            if (string.Equals(status, RdpStatusDisabled, StringComparison.OrdinalIgnoreCase))
            {
                return Drawing.Color.Red;
            }

            return Drawing.Color.White;
        }

        private void DrawWallpaperBase(Drawing.Graphics g, int width, int height)
        {
            var path = GetBaseWallpaperPath();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                g.Clear(Drawing.Color.Black);
                return;
            }

            try
            {
                using (var src = new Drawing.Bitmap(path))
                {
                    var scale = Math.Max((double)width / src.Width, (double)height / src.Height);
                    var drawWidth = (int)Math.Ceiling(src.Width * scale);
                    var drawHeight = (int)Math.Ceiling(src.Height * scale);
                    var x = (width - drawWidth) / 2;
                    var y = (height - drawHeight) / 2;
                    g.DrawImage(src, new Drawing.Rectangle(x, y, drawWidth, drawHeight));
                }
            }
            catch
            {
                g.Clear(Drawing.Color.Black);
            }
        }

        private string GetCurrentWallpaperPath()
        {
            try
            {
                var sb = new StringBuilder(260);
                if (SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
                {
                    return sb.ToString();
                }
            }
            catch
            {
            }

            return null;
        }

        private void InitializeWallpaperBase()
        {
            _baseWallpaperPath = LoadBaseWallpaperPath();
            var current = GetCurrentWallpaperPath();
            if (!string.IsNullOrWhiteSpace(current) && !IsOutputWallpaper(current))
            {
                _baseWallpaperPath = current;
                SaveBaseWallpaperPath(current);
            }
        }

        private void CheckWallpaperChange()
        {
            var current = GetCurrentWallpaperPath();
            if (string.IsNullOrWhiteSpace(current))
            {
                return;
            }

            if (string.Equals(current, _lastWallpaperPathSeen, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastWallpaperPathSeen = current;

            if (!IsOutputWallpaper(current))
            {
                _baseWallpaperPath = current;
                SaveBaseWallpaperPath(current);
                Log("Wallpaper changed: " + current);
                RefreshInfo();
            }
        }

        private string GetBaseWallpaperPath()
        {
            if (!string.IsNullOrWhiteSpace(_baseWallpaperPath) && File.Exists(_baseWallpaperPath))
            {
                return _baseWallpaperPath;
            }

            var current = GetCurrentWallpaperPath();
            if (!string.IsNullOrWhiteSpace(current) && !IsOutputWallpaper(current) && File.Exists(current))
            {
                _baseWallpaperPath = current;
                SaveBaseWallpaperPath(current);
                return current;
            }

            return current;
        }

        private string LoadBaseWallpaperPath()
        {
            try
            {
                if (File.Exists(_baseWallpaperPathFile))
                {
                    var path = File.ReadAllText(_baseWallpaperPathFile).Trim();
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        return path;
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private void SaveBaseWallpaperPath(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(_baseWallpaperPathFile);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(_baseWallpaperPathFile, path ?? string.Empty);
            }
            catch
            {
            }
        }

        private bool IsOutputWallpaper(string path)
        {
            var output = GetWallpaperOutputPath();
            return !string.IsNullOrWhiteSpace(output) &&
                   string.Equals(path, output, StringComparison.OrdinalIgnoreCase);
        }

        private string GetWallpaperOutputPath()
        {
            if (!string.IsNullOrWhiteSpace(_wallpaperOutputPath))
            {
                return _wallpaperOutputPath;
            }

            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoWallpaper");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            return Path.Combine(dir, "wallpaper.bmp");
        }

        private void SetWallpaper(string path)
        {
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        private void Log(string message)
        {
            try
            {
                var dir = Path.GetDirectoryName(_logPath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.AppendAllText(_logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine);
            }
            catch
            {
            }
        }

        private static int ReadIntSetting(string key, int defaultValue)
        {
            var value = ConfigurationManager.AppSettings[key];
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : defaultValue;
        }

        private static double ReadDoubleSetting(string key, double defaultValue)
        {
            var value = ConfigurationManager.AppSettings[key];
            double parsed;
            return double.TryParse(value, out parsed) ? parsed : defaultValue;
        }

        private static string ReadStringSetting(string key, string defaultValue)
        {
            var value = ConfigurationManager.AppSettings[key];
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }

        private const string RdpStatusActive = "Activo";
        private const string RdpStatusAttention = "Atencion";
        private const string RdpStatusDisabled = "Desactivado";
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);
    }
}
