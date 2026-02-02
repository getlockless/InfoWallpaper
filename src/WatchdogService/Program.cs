using System.ServiceProcess;

namespace WatchdogService
{
    internal static class Program
    {
        private static void Main()
        {
            ServiceBase.Run(new Watchdog());
        }
    }
}