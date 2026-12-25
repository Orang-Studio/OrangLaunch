using System.Text.Json;
using System.Text.RegularExpressions;
namespace OrangLauncher.Backend
{
    public static class LwjglVersions
    {
        private const string MetaUrl = "https://meta.prismlauncher.org/v1/org.lwjgl3/";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
        public static bool IsLwjgl(VersionLibrary lib) => lib.Name.StartsWith("org.lwjgl:", StringComparison.Ordinal);
        public static bool IsLwjgl2(VersionLibrary lib) => lib.Name.StartsWith("org.lwjgl.lwjgl:", StringComparison.Ordinal);
        public static async Task<List<string>> ListAsync()
        {
            using var index = JsonDocument.Parse(await Http.GetStringAsync(MetaUrl + "index.json"));
            return index.RootElement.GetProperty("versions").EnumerateArray().Select(v => v.GetProperty("version").GetString() ?? "").Where(IsVersion).ToList();
        }
        public static bool IsVersion(string text) => Regex.IsMatch(text, @"^\d+(\.\d+)+(-[a-z0-9.]+)?$");
        public static async Task<List<VersionLibrary>> LibrariesAsync(string version, string cacheDir, CancellationToken ct = default)
        {
            if (!IsVersion(version)) throw new InvalidDataException($"Bad LWJGL version: {version}");
            var cached = Path.Combine(cacheDir, $"lwjgl-{version}.json");
            if (!File.Exists(cached)) await Downloader.GetAsync($"{MetaUrl}{version}.json", cached, ct: ct);
            return Parse(File.ReadAllText(cached));
        }
        public static List<VersionLibrary> Parse(string json)
        {
            using var meta = JsonDocument.Parse(json);
            var libraries = meta.RootElement.GetProperty("libraries").Deserialize<List<VersionLibrary>>() ?? [];
            foreach (var lib in libraries)
            {
                if (lib.Downloads?.Artifact is { } artifact) artifact.Path = VersionRules.MavenPath(lib.Name);
                foreach (var native in lib.Downloads?.Classifiers ?? [])
                    native.Value.Path = VersionRules.MavenPath($"{lib.Name}:{native.Key}");
            }
            return libraries;
        }
    }
}
