using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace OrangLauncher.Managers
{
    public sealed record JavaDownload(Version Version, string Url, string Hash, string Vendor);
    public static class JavaReleases
    {
        private static readonly HttpClient Http = CreateClient();
        private static readonly Dictionary<(int, JavaArchitecture), JavaDownload> Found = new();
        // first builds without CVE-2026-114938
        private static readonly Dictionary<int, Version> FirstSafe = new()
        {
            [17] = new(17, 0, 21, 1),
            [21] = new(21, 0, 13, 1),
            [25] = new(25, 0, 5, 1),
            [26] = new(26, 0, 2, 1),
            [27] = new(27, 0, 1, 1)
        };
        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "OrangLauncher");
            return client;
        }
        // Liberica is the vendor that lists Windows 7 and it stops at 25 there
        public static int[] MajorsFor(Version windows) => windows.Major < 10 ? [8, 17, 21, 25] : [8, 17, 21, 25, 27];
        public static bool Exists(int major, JavaArchitecture arch) => arch == JavaArchitecture.X64 || major <= 21;
        public static Version? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var old = Regex.Match(text!.Trim(), @"^(?:1\.8\.0_|8u)(\d+)");
            if (old.Success) return new Version(8, 0, int.Parse(old.Groups[1].Value), 0);
            var m = Regex.Match(text.Trim(), @"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            int Part(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            return Part(1) == 1 ? new Version(Part(2), 0, 0, 0) : new Version(Part(1), Part(2), Part(3), Part(4));
        }
        public static bool IsVulnerable(Version? version, bool performanceBuild = false)
        {
            if (version == null) return false;
            if (version.Major == 8) return performanceBuild && version.Build < 513;
            if (version.Major is 18 or 19 or 20 or 22 or 23 or 24) return true;
            return FirstSafe.TryGetValue(version.Major, out var safe) && version < safe;
        }
        public static Version? Installed(string javaExe)
        {
            try
            {
                var home = Path.GetDirectoryName(Path.GetDirectoryName(javaExe));
                var release = home == null ? null : Path.Combine(home, "release");
                if (release == null || !File.Exists(release)) return null;
                var line = File.ReadLines(release).FirstOrDefault(l => l.StartsWith("JAVA_VERSION=", StringComparison.Ordinal));
                return Parse(line?["JAVA_VERSION=".Length..].Trim('"', ' '));
            }
            catch { return null; }
        }
        public static bool IsVulnerable(string javaExe)
        {
            var version = Installed(javaExe);
            return IsVulnerable(version, version is { Major: 8, Build: < 513 } && IsPerformanceBuild(javaExe));
        }
        private static bool IsPerformanceBuild(string javaExe)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(javaExe)!, "java.exe"), "-version")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using var process = Process.Start(psi);
                if (process == null) return false;
                var output = process.StandardError.ReadToEndAsync();
                if (process.WaitForExit(5000)) return output.Result.Contains("perf", StringComparison.OrdinalIgnoreCase);
                process.Kill();
            }
            catch { }
            return false;
        }
        public static List<string> MitigationArgs(string javaExe, Action<string>? log = null)
        {
            var version = Installed(javaExe);
            if (version == null || version.Major < 17 || !IsVulnerable(version)) return [];
            log?.Invoke($"[Java] Java {version} has the CVE-2026-114938 bug, adding -XX:-UseBASE64Intrinsics");
            return ["-XX:-UseBASE64Intrinsics"];
        }
        public static async Task<JavaDownload?> LatestAsync(int major, JavaArchitecture arch, CancellationToken ct = default)
        {
            lock (Found)
                if (Found.TryGetValue((major, arch), out var known)) return known;
            // Adoptium stopped making 32-bit builds, its last ones are old
            var result = WindowsInfo.IsBefore10 || arch == JavaArchitecture.X86 ? null : await TryAsync(() => AdoptiumAsync(major, ct), ct);
            result ??= await TryAsync(() => LibericaAsync(major, arch, ct), ct);
            if (result != null)
                lock (Found) Found[(major, arch)] = result;
            return result;
        }
        private static async Task<JavaDownload?> TryAsync(Func<Task<JavaDownload?>> source, CancellationToken ct)
        {
            try { return await source(); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Debug.WriteLine($"[Java] {ex.Message}");
                return null;
            }
        }
        private static string[] Bundles(int major) => major >= 27 ? ["jdk", "jre"] : ["jre", "jdk"];
        private static async Task<string?> ReadAsync(string url, CancellationToken ct)
        {
            using var response = await Http.GetAsync(url, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync() : null;
        }
        private static async Task<JavaDownload?> AdoptiumAsync(int major, CancellationToken ct)
        {
            foreach (var bundle in Bundles(major))
            {
                var json = await ReadAsync($"https://api.adoptium.net/v3/assets/latest/{major}/hotspot?os=windows&architecture=x64&image_type={bundle}", ct);
                if (json != null && ParseAdoptium(json) is { } found) return found;
            }
            return null;
        }
        private static async Task<JavaDownload?> LibericaAsync(int major, JavaArchitecture arch, CancellationToken ct)
        {
            foreach (var bundle in Bundles(major))
            {
                var json = await ReadAsync($"https://api.bell-sw.com/v1/liberica/releases?version-feature={major}&os=windows&arch=x86&bitness={(arch == JavaArchitecture.X86 ? 32 : 64)}&bundle-type={bundle}&package-type=zip&version-modifier=latest", ct);
                if (json != null && ParseLiberica(json) is { } found) return found;
            }
            return null;
        }
        public static JavaDownload? ParseAdoptium(string json)
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var package = item.GetProperty("binary").GetProperty("package");
                var url = package.GetProperty("link").GetString();
                var hash = package.GetProperty("checksum").GetString();
                var info = item.GetProperty("version");
                var version = Parse(info.TryGetProperty("openjdk_version", out var full) ? full.GetString() : info.GetProperty("semver").GetString());
                if (!string.IsNullOrEmpty(url) && hash is { Length: 64 } && version != null)
                    return new JavaDownload(version, url!, hash, "Adoptium");
            }
            return null;
        }
        // the answer can hold two builds and the first one is not always the newest
        public static JavaDownload? ParseLiberica(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.EnumerateArray()
                .Select(item => (Version: Parse(item.GetProperty("version").GetString()), Url: item.GetProperty("downloadUrl").GetString(), Hash: item.GetProperty("sha1").GetString()))
                .Where(x => x.Version != null && !string.IsNullOrEmpty(x.Url) && x.Hash is { Length: 40 })
                .OrderByDescending(x => x.Version)
                .Select(x => new JavaDownload(x.Version!, x.Url!, x.Hash!, "Liberica"))
                .FirstOrDefault();
        }
    }
}
