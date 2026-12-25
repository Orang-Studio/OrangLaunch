using System.Diagnostics;
#if NETFRAMEWORK
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
#endif
namespace OrangLauncher.Managers
{
    public static class FileLinks
    {
        public static bool IsLink(string path)
        {
            try
            {
                if (Directory.Exists(path)) return TargetOf(path, true) != null || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
                if (File.Exists(path)) return TargetOf(path, false) != null;
            }
            catch { }
            return false;
        }
        public static string? LinkTarget(string path)
        {
            try
            {
                if (Directory.Exists(path)) return TargetOf(path, true);
                if (File.Exists(path)) return TargetOf(path, false);
            }
            catch { }
            return null;
        }
#if NETFRAMEWORK
        private const int GetReparsePoint = 0x000900A8, MaxReparseSize = 16384;
        private const uint MountPoint = 0xA0000003, SymbolicLink = 0xA000000C;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, int code, IntPtr input, int inputSize, byte[] output, int outputSize, out int written, IntPtr overlapped);
        private static string? TargetOf(string path, bool directory)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return null;
            // open the link and not what it points to
            using var handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0x02200000, IntPtr.Zero);
            var data = new byte[MaxReparseSize];
            if (handle.IsInvalid || !DeviceIoControl(handle, GetReparsePoint, IntPtr.Zero, 0, data, data.Length, out _, IntPtr.Zero)) return null;
            return ParseReparsePoint(data);
        }
        public static string? ParseReparsePoint(byte[] data)
        {
            var tag = BitConverter.ToUInt32(data, 0);
            if (tag is not (MountPoint or SymbolicLink)) return null;
            int names = tag == SymbolicLink ? 20 : 16;
            var target = Encoding.Unicode.GetString(data, names + BitConverter.ToUInt16(data, 8), BitConverter.ToUInt16(data, 10));
            return target.StartsWith(@"\??\") ? target[4..] : target;
        }
#else
        private static string? TargetOf(string path, bool directory)
            => directory ? new DirectoryInfo(path).LinkTarget : new FileInfo(path).LinkTarget;
#endif
        public static string Resolve(string path)
        {
            var target = LinkTarget(path);
            if (string.IsNullOrEmpty(target)) return path;
            return Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, target));
        }
        public static bool PointsTo(string link, string target)
        {
            var t = LinkTarget(link);
            if (string.IsNullOrEmpty(t)) return false;
            static string Norm(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.StartsWith(@"\??\") ? p[4..] : p));
            return string.Equals(Norm(t), Norm(target), StringComparison.OrdinalIgnoreCase);
        }
        public static void RemoveLink(string path)
        {
            if (Directory.Exists(path)) Directory.Delete(path, false);
            else if (File.Exists(path)) File.Delete(path);
        }
        public static void RemoveLinksUnder(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (var dir in Directory.GetDirectories(root))
                {
                    if (IsLink(dir)) RemoveLink(dir);
                }
            }
            catch { }
        }
        public static void CreateDirectoryJunction(string link, string target)
        {
            Directory.CreateDirectory(target);
#if !NETFRAMEWORK
            try
            {
                Directory.CreateSymbolicLink(link, target);
                return;
            }
            catch { }
#endif
            var psi = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add("mklink");
            psi.ArgumentList.Add("/J");
            psi.ArgumentList.Add(link);
            psi.ArgumentList.Add(target);
            using var p = Process.Start(psi) ?? throw new IOException("mklink failed to start");
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            if (p.ExitCode != 0 || !Directory.Exists(link))
                throw new IOException($"mklink /J failed: {err.Trim()}");
        }
    }
}