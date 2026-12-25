using System.Diagnostics;
using System.IO.Compression;
namespace OrangLauncher.Managers
{
    public enum JavaArchitecture { X86, X64 }
    public class JavaInstallation
    {
        public int MajorVersion { get; set; }
        public string Path { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public bool IsManaged { get; set; }
    }
    public static class JavaManager
    {
        public static event Action<string>? OnProgressChanged;
        public static event Action<int>? OnProgressPercentChanged;
        private static void ReportProgress(string msg) => OnProgressChanged?.Invoke(msg);
        private static void ReportPercent(int pct) => OnProgressPercentChanged?.Invoke(pct);
        public static JavaArchitecture PreferredArchitecture
        {
            get
            {
                LoadPreferenceIfNeeded();
                return Environment.Is64BitOperatingSystem ? _preferredArchitecture : JavaArchitecture.X86;
            }
            set { _preferredArchitecture = value; SavePreference(); }
        }
        private static JavaArchitecture _preferredArchitecture = JavaArchitecture.X64;
        private static bool _preferenceLoaded;
        private static string PreferenceFilePath => System.IO.Path.Combine(PlatformPaths.GetDataDir(), "java_architecture.txt");
        private static void LoadPreferenceIfNeeded()
        {
            if (_preferenceLoaded) return;
            _preferenceLoaded = true;
            try
            {
                if (File.Exists(PreferenceFilePath) &&
                    Enum.TryParse<JavaArchitecture>(File.ReadAllText(PreferenceFilePath).Trim(), true, out var arch))
                    _preferredArchitecture = arch;
            }
            catch { }
        }
        private static void SavePreference()
        {
            try { File.WriteAllText(PreferenceFilePath, _preferredArchitecture.ToString()); }
            catch { }
        }
        public static List<JavaArchitecture> GetAvailableArchitectures(int majorVersion)
        {
            var all = Environment.Is64BitOperatingSystem ? new[] { JavaArchitecture.X86, JavaArchitecture.X64 } : [JavaArchitecture.X86];
            return all.Where(a => JavaReleases.Exists(majorVersion, a)).ToList();
        }
        public static JavaArchitecture ResolveArchitecture(int majorVersion, JavaArchitecture? requested = null)
        {
            var want = requested ?? PreferredArchitecture;
            var available = GetAvailableArchitectures(majorVersion);
            if (available.Contains(want)) return want;
            return available.Contains(JavaArchitecture.X64) ? JavaArchitecture.X64 : available.FirstOrDefault();
        }

        public static string GetJavaInstallDir()
        {
            var dir = System.IO.Path.Combine(PlatformPaths.GetDataDir(), "java");
            Directory.CreateDirectory(dir);
            return dir;
        }
        private static string ArchSuffix(JavaArchitecture arch) => arch == JavaArchitecture.X86 ? "x86" : "x64";
        public static string GetJavaDir(int majorVersion, JavaArchitecture? architecture = null)
        {
            var arch = ResolveArchitecture(majorVersion, architecture);
            return System.IO.Path.Combine(GetJavaInstallDir(), $"java-{majorVersion}-{ArchSuffix(arch)}");
        }
        private static string GetLegacyJavaDir(int majorVersion)
            => System.IO.Path.Combine(GetJavaInstallDir(), $"java-{majorVersion}");
        public static bool IsJavaInstalled(int majorVersion, JavaArchitecture? architecture = null)
            => GetJavaPath(majorVersion, architecture) != null;
        public static string? GetJavaPath(int majorVersion, JavaArchitecture? architecture = null)
        {
            foreach (var dir in new[] { GetJavaDir(majorVersion, architecture), GetLegacyJavaDir(majorVersion) })
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    var javaw = Directory.GetFiles(dir, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault();
                    if (javaw != null) return javaw;
                }
                catch { }
            }
            return null;
        }
        public static void SwapFolder(string stage, string installDir, string old)
        {
            if (Directory.Exists(old)) Directory.Delete(old, true);
            // a running game keeps its files open, the move then fails and the old Java stays
            if (Directory.Exists(installDir)) Directory.Move(installDir, old);
            try { Directory.Move(stage, installDir); }
            catch when (Directory.Exists(old))
            {
                Directory.Move(old, installDir);
                throw;
            }
        }
        public static async Task InstallJavaAsync(int majorVersion, JavaArchitecture? architecture = null)
        {
            var arch = ResolveArchitecture(majorVersion, architecture);
            if (!GetAvailableArchitectures(majorVersion).Contains(arch))
                throw new Exception(LocalizationManager.T("JAVA_NEEDS_64BIT", "Java {major} needs 64-bit Windows.", ("major", majorVersion)));
            var label = $"Java {majorVersion} ({ArchSuffix(arch)})";
            ReportProgress($"Looking up {label}...");
            ReportPercent(5);
            var release = await JavaReleases.LatestAsync(majorVersion, arch)
                ?? throw new Exception(LocalizationManager.T("JAVA_NOT_FOUND", "Could not find a download for Java {major}.", ("major", majorVersion)));
            var installDir = GetJavaDir(majorVersion, arch);
            var stage = $"{installDir}.new";
            var old = $"{installDir}.old";
            var zip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oranglauncher_java_{Guid.NewGuid():N}.zip");
            try
            {
                ReportProgress($"Downloading {label} {release.Version} from {release.Vendor}...");
                await Backend.Downloader.GetAsync(release.Url, zip, release.Hash, 0, (done, total) =>
                {
                    if (total > 0) ReportPercent((int)(10 + done * 60.0 / total));
                });
                ReportProgress($"Extracting {label}...");
                ReportPercent(75);
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
                await Task.Run(() => ZipFile.ExtractToDirectory(zip, stage));
                // the zip has one folder named after the version, without it javaw.exe keeps its place after updates
                var inside = Directory.GetFileSystemEntries(stage);
                SwapFolder(inside.Length == 1 && Directory.Exists(inside[0]) ? inside[0] : stage, installDir, old);
                ReportProgress($"{label} installed successfully!");
                ReportPercent(100);
            }
            finally
            {
                foreach (var leftover in new[] { stage, old })
                    try { if (Directory.Exists(leftover)) Directory.Delete(leftover, true); } catch { }
                try { File.Delete(zip); } catch { }
            }
        }
        public static void UninstallJava(int majorVersion, JavaArchitecture? architecture = null)
        {
            var dir = GetJavaDir(majorVersion, architecture);
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
                Debug.WriteLine($"[JavaManager] Uninstalled Java {majorVersion} from {dir}");
            }
        }
        public static List<JavaInstallation> GetAllJavaInstallations()
        {
            var results = new List<JavaInstallation>();
            foreach (var version in GetAvailableVersions())
            {
                foreach (var arch in GetAvailableArchitectures(version))
                {
                    var dir = GetJavaDir(version, arch);
                    if (!Directory.Exists(dir)) continue;
                    var path = Directory.Exists(dir) ? Directory.GetFiles(dir, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault() : null;
                    if (path != null)
                    {
                        results.Add(new JavaInstallation
                        {
                            MajorVersion = version,
                            Path = path,
                            DisplayName = $"Java {version} ({ArchSuffix(arch)} - Managed)",
                            IsManaged = true
                        });
                    }
                }
                var legacyDir = GetLegacyJavaDir(version);
                if (Directory.Exists(legacyDir))
                {
                    try
                    {
                        var path = Directory.GetFiles(legacyDir, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault();
                        if (path != null && !results.Any(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                        {
                            results.Add(new JavaInstallation
                            {
                                MajorVersion = version,
                                Path = path,
                                DisplayName = $"Java {version} (Managed)",
                                IsManaged = true
                            });
                        }
                    }
                    catch { }
                }
            }
            var mcRuntime = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                ".minecraft", "runtime");
            if (Directory.Exists(mcRuntime))
            {
                var runtimeMap = new Dictionary<string, int>
                {
                    ["java-runtime-alpha"] = 8,
                    ["java-runtime-beta"] = 16,
                    ["java-runtime-gamma"] = 17,
                    ["java-runtime-delta"] = 21,
                };
                foreach (var (component, ver) in runtimeMap)
                {
                    try
                    {
                        var compDir = System.IO.Path.Combine(mcRuntime, component);
                        if (Directory.Exists(compDir))
                        {
                            var javaw = Directory.GetFiles(compDir, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault();
                            if (javaw != null && !results.Any(r => r.Path.Equals(javaw, StringComparison.OrdinalIgnoreCase)))
                            {
                                results.Add(new JavaInstallation
                                { MajorVersion = ver, Path = javaw, DisplayName = $"Java {ver} (Minecraft Runtime)", IsManaged = false });
                            }
                        }
                    }
                    catch { }
                }
            }
            var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(javaHome))
            {
                var javaw = System.IO.Path.Combine(javaHome, "bin", "javaw.exe");
                if (File.Exists(javaw) && !results.Any(r => r.Path.Equals(javaw, StringComparison.OrdinalIgnoreCase)))
                {
                    results.Add(new JavaInstallation
                    { MajorVersion = 0, Path = javaw, DisplayName = $"System Java (JAVA_HOME)", IsManaged = false });
                }
            }
            return results;
        }
        public static int[] GetAvailableVersions() => JavaReleases.MajorsFor(WindowsInfo.Version);
    }
}