using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
namespace OrangLauncher.Managers
{
    // gives one program on Windows 7 the system functions of newer Windows
    public static class VxKex
    {
        public const string Version = "1.2.3.2383";
        private const string Url = "https://github.com/i486/VxKex/releases/download/Version1.2.3.2383/KexSetup_Release_1_2_3_2383.exe";
        private const string Sha256 = "ccf22520d4f7c2c75dcc5366a53d0b4030a942e8188cbe241d0e19bb19fca4fe";
        private const string HelperArg = "--vxkex";
        private const string ProgramsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
        private const int UacRefused = 1223;
        private static readonly SemaphoreSlim Busy = new(1);
        // Java 25 and the files that come with 26.x ask for newer functions, older games do not
        public static bool IsNeeded(int java, Version? windows = null, bool? is64Bit = null)
            => java > 21 && (windows ?? WindowsInfo.Version) is { Major: 6, Minor: 1 } && (is64Bit ?? Environment.Is64BitOperatingSystem);
        // a Java from somewhere else belongs to the user and stays as it is
        public static bool MayChange(string javaExe, string javaFolder)
            => Path.GetFullPath(javaExe).StartsWith(Path.GetFullPath(javaFolder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        public static bool IsKexSwitch(int globalFlag, string? verifierDlls)
            => (globalFlag & 0x100) != 0 && (verifierDlls ?? "").Split(' ').Contains("kexdll.dll", StringComparer.OrdinalIgnoreCase);
        private static RegistryKey Machine() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        private static string? ConfigTool()
        {
            using var machine = Machine();
            using var key = machine.OpenSubKey(@"Software\VXsoft\VxKex");
            var tool = key?.GetValue("KexDir") is string dir ? Path.Combine(dir, "KexCfg.exe") : null;
            return tool != null && key!.GetValue("InstalledVersion") != null && File.Exists(tool) ? tool : null;
        }
        public static bool IsInstalled => ConfigTool() != null;
        public static bool IsOn(string exe)
        {
            using var machine = Machine();
            using var programs = machine.OpenSubKey($@"{ProgramsKey}\{Path.GetFileName(exe)}");
            if (programs?.GetValue("UseFilter") is not int and not 0) return false;
            foreach (var name in programs.GetSubKeyNames())
            {
                using var key = programs.OpenSubKey(name);
                if (string.Equals(key?.GetValue("FilterFullPath") as string, exe, StringComparison.OrdinalIgnoreCase))
                    return IsKexSwitch(key!.GetValue("GlobalFlag") as int? ?? 0, key.GetValue("VerifierDlls") as string);
            }
            return false;
        }
        // false when the user said no to the admin question
        public static async Task<bool> TurnOnAsync(string exe, Action<string>? log = null, CancellationToken ct = default)
        {
            await Busy.WaitAsync(ct);
            var setup = "";
            try
            {
                if (IsInstalled && IsOn(exe)) return true;
                if (!IsInstalled)
                {
                    setup = Path.Combine(Path.GetTempPath(), $"oranglauncher_vxkex_{Guid.NewGuid():N}.exe");
                    log?.Invoke($"[VxKex] Downloading VxKex {Version}...");
                    await Backend.Downloader.GetAsync(Url, setup, Sha256, 0, null, ct);
                }
                log?.Invoke($"[VxKex] {(setup.Length > 0 ? "Installing and turning on" : "Turning on")} for {exe}");
                var start = new ProcessStartInfo(Environment.ProcessPath!, $"{HelperArg} \"{setup}\" \"{exe}\"") { UseShellExecute = true, Verb = "runas" };
                try
                {
                    using var helper = Process.Start(start);
                    if (helper != null) await helper.WaitForExitAsync(ct);
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == UacRefused) { return false; }
                if (!IsInstalled || !IsOn(exe)) throw new InvalidOperationException("VxKex did not turn on");
                return true;
            }
            finally
            {
                if (setup.Length > 0) try { File.Delete(setup); } catch { }
                Busy.Release();
            }
        }
        // the launcher starts itself once as admin, so there is only one question
        public static bool RunHelper(string[] args)
        {
            if (args.Length != 3 || args[0] != HelperArg) return false;
            try
            {
                if (args[1].Length > 0)
                {
                    // the open handle keeps others from swapping the file after the check
                    using var held = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (Backend.Downloader.HashFile(args[1], 64) != Sha256) return true;
                    Wait(args[1], "/SILENTUNATTEND");
                }
                if (ConfigTool() is { } tool) Wait(tool, $"/EXE:\"{args[2]}\" /ENABLE:1 /DISABLEFORCHILD:1");
            }
            catch (Exception ex) { Debug.WriteLine($"[VxKex] {ex.Message}"); }
            return true;
        }
        private static void Wait(string exe, string arguments)
        {
            using var process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false });
            process?.WaitForExit();
        }
    }
}
