using OrangLauncher.Managers;
namespace OrangLauncher
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (GameBarFix.IsNoopLaunch(args) || VxKex.RunHelper(args)) return;
#if NETFRAMEWORK
            // Windows 7 has TLS 1.2 but leaves it off
            if (WindowsInfo.IsBefore10) System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
            System.Net.ServicePointManager.DefaultConnectionLimit = 64;
#endif
            StartupState.CaptureArgs(args);
            if (StartupState.TryHandOffToRunningInstance()) return;
            StartupState.RegisterMrpackFileAssociation();
            StartupState.StartListening();
            EntryPoint.Run();
}   }   }