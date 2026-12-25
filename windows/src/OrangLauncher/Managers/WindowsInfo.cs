using System.Runtime.InteropServices;
namespace OrangLauncher.Managers
{
    public static class WindowsInfo
    {
        // Environment.OSVersion lies to programs without a manifest
        public static Version Version { get; } = Read();
        public static bool IsBefore10 => Version.Major < 10;
        public static bool IsBefore8 => Version < new Version(6, 2);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OsVersionInfo
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string ServicePack;
        }
        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref OsVersionInfo info);
        private static Version Read()
        {
            try
            {
                var info = new OsVersionInfo { Size = Marshal.SizeOf<OsVersionInfo>() };
                if (RtlGetVersion(ref info) == 0) return new Version(info.Major, info.Minor, info.Build);
            }
            catch { }
            return Environment.OSVersion.Version;
        }
    }
}
