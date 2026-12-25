using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace OrangLauncher.Backend
{
    public static class LoaderChoice
    {
        public static bool IsStable(string version)
            => !new[] { "alpha", "beta", "pre", "rc" }.Any(tag => version.Contains(tag, StringComparison.OrdinalIgnoreCase));
    }
    public class FabricInstaller
    {
        private const string MetaApi = "https://meta.fabricmc.net/v2";
        private readonly HttpClient _http;
        public FabricInstaller(HttpClient? http = null)
        {
            _http = http ?? new HttpClient();
        }
        public async Task<List<string>> GetLoaderVersionsAsync(string mcVersion)
        {
            var url = $"{MetaApi}/versions/loader/{Uri.EscapeDataString(mcVersion)}";
            var json = await _http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var versions = new List<string>();
            var stable = new HashSet<string>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var loader = item.GetProperty("loader");
                var loaderVersion = loader.GetProperty("version").GetString();
                if (string.IsNullOrEmpty(loaderVersion)) continue;
                versions.Add(loaderVersion!);
                if (LoaderChoice.IsStable(loaderVersion!) && !(loader.TryGetProperty("stable", out var flag) && flag.ValueKind == JsonValueKind.False))
                    stable.Add(loaderVersion!);
            }
            return versions.OrderByDescending(stable.Contains).ToList();
        }
        public async Task<string> Install(string mcVersion, MinecraftPath path, string? loaderVersion = null)
        {
            if (string.IsNullOrEmpty(loaderVersion))
            {
                var versions = await GetLoaderVersionsAsync(mcVersion);
                loaderVersion = versions.FirstOrDefault()
                    ?? throw new Exception($"No Fabric loader versions found for MC {mcVersion}");
            }
            var versionJsonUrl = $"{MetaApi}/versions/loader/{Uri.EscapeDataString(mcVersion)}/{Uri.EscapeDataString(loaderVersion!)}/profile/json";
            var versionJson = await _http.GetStringAsync(versionJsonUrl);
            using var doc = JsonDocument.Parse(versionJson);
            var versionId = doc.RootElement.GetProperty("id").GetString()
                ?? $"fabric-loader-{loaderVersion}-{mcVersion}";
            var versionDir = path.GetVersionDir(versionId);
            Directory.CreateDirectory(versionDir);
            var jsonPath = path.GetVersionJsonPath(versionId);
            await File.WriteAllTextAsync(jsonPath, versionJson);
            return versionId;
        }
    }
    public class QuiltInstaller
    {
        private const string MetaApi = "https://meta.quiltmc.org/v3";
        private readonly HttpClient _http;
        public QuiltInstaller(HttpClient? http = null)
        {
            _http = http ?? new HttpClient();
        }
        public async Task<List<string>> GetLoaderVersionsAsync(string mcVersion)
        {
            var url = $"{MetaApi}/versions/loader/{Uri.EscapeDataString(mcVersion)}";
            var json = await _http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var versions = new List<string>();
            var stable = new HashSet<string>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var loader = item.GetProperty("loader");
                var loaderVersion = loader.GetProperty("version").GetString();
                if (string.IsNullOrEmpty(loaderVersion)) continue;
                versions.Add(loaderVersion!);
                if (LoaderChoice.IsStable(loaderVersion!) && !(loader.TryGetProperty("stable", out var flag) && flag.ValueKind == JsonValueKind.False))
                    stable.Add(loaderVersion!);
            }
            return versions.OrderByDescending(stable.Contains).ToList();
        }
        public async Task<string> Install(string mcVersion, MinecraftPath path, string? loaderVersion = null)
        {
            if (string.IsNullOrEmpty(loaderVersion))
            {
                var versions = await GetLoaderVersionsAsync(mcVersion);
                loaderVersion = versions.FirstOrDefault()
                    ?? throw new Exception($"No Quilt loader versions found for MC {mcVersion}");
            }
            var versionJsonUrl = $"{MetaApi}/versions/loader/{Uri.EscapeDataString(mcVersion)}/{Uri.EscapeDataString(loaderVersion!)}/profile/json";
            var versionJson = await _http.GetStringAsync(versionJsonUrl);
            using var doc = JsonDocument.Parse(versionJson);
            var versionId = doc.RootElement.GetProperty("id").GetString()
                ?? $"quilt-loader-{loaderVersion}-{mcVersion}";
            var versionDir = path.GetVersionDir(versionId);
            Directory.CreateDirectory(versionDir);
            var jsonPath = path.GetVersionJsonPath(versionId);
            await File.WriteAllTextAsync(jsonPath, versionJson);
            System.Diagnostics.Debug.WriteLine($"[Quilt] Installed version JSON: {jsonPath}");
            System.Diagnostics.Debug.WriteLine($"[Quilt] Version ID: {versionId}");
            return versionId;
        }
    }
    public class ForgeInstaller
    {
        private const string ForgePromosUrl = "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json";
        private const string ForgeMavenBase = "https://maven.minecraftforge.net/net/minecraftforge/forge";
        private readonly MinecraftLauncher _launcher;
        private readonly HttpClient _http;
        public Action<string>? OnProgress { get; set; }
        public ForgeInstaller(MinecraftLauncher launcher, HttpClient? http = null)
        {
            _launcher = launcher;
            _http = http ?? new HttpClient();
        }
        public async Task<string?> GetRecommendedVersionAsync(string mcVersion)
        {
            var json = await _http.GetStringAsync(ForgePromosUrl);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("promos", out var promos))
            {
                if (promos.TryGetProperty($"{mcVersion}-recommended", out var rec))
                    return rec.GetString();
                if (promos.TryGetProperty($"{mcVersion}-latest", out var latest))
                    return latest.GetString();
            }
            return null;
        }
        // some builds before 1.11 repeat the game version at the end
        public static string FullForgeVersion(List<string> all, string version)
            => all.Contains(version) ? version : all.FirstOrDefault(v => v.StartsWith(version + "-", StringComparison.Ordinal)) ?? version;
        public async Task<string> Install(string mcVersion, string? forgeVersion = null)
        {
            if (string.IsNullOrEmpty(forgeVersion))
                forgeVersion = await GetRecommendedVersionAsync(mcVersion)
                    ?? throw new Exception($"No Forge versions found for MC {mcVersion}");
            forgeVersion = FullForgeVersion(await Managers.LoaderVersionService.FetchAsync("forge", mcVersion), forgeVersion!);
            var fullVersion = $"{mcVersion}-{forgeVersion}";
            var path = new MinecraftPath(Managers.PlatformPaths.GetMinecraftDir());
            path.CreateDirectories();
            using var temp = new InstallerFiles("forge");
            var installer = temp.Path("installer.jar");
            await Downloader.GetAsync($"{ForgeMavenBase}/{fullVersion}/forge-{fullVersion}-installer.jar", installer);
            return await InstallerProfile.InstallAsync(_launcher, path, installer, $"{mcVersion}-forge-{forgeVersion}", mcVersion, temp, OnProgress);
        }
    }
    public sealed class InstallerFiles : IDisposable
    {
        public string Root { get; }
        public InstallerFiles(string name)
        {
            Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oranglauncher_{name}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(Root);
        }
        public string Path(string relative) => Downloader.Inside(Root, relative);
        public void Dispose()
        {
            try { Directory.Delete(Root, true); } catch { }
        }
    }
    public static class InstallerProfile
    {
        public static async Task<string> InstallAsync(MinecraftLauncher launcher, MinecraftPath path, string installer, string versionId, string mcVersion, InstallerFiles temp, Action<string>? onProgress)
        {
            JsonObject profile, version;
            using (var zip = ZipFile.OpenRead(installer))
            {
                profile = ReadJson(zip, "install_profile.json") ?? new JsonObject();
                version = ReadJson(zip, "version.json") ?? profile["versionInfo"]?.DeepClone().AsObject()
                    ?? throw new Exception("The installer has no version file");
                foreach (var entry in zip.Entries)
                    if (entry.FullName.StartsWith("maven/", StringComparison.Ordinal) && entry.Name.Length > 0)
                        Extract(entry, Downloader.Inside(path.Libraries, entry.FullName["maven/".Length..]), false);
                var legacy = profile["install"];
                if (Text(legacy?["filePath"]) is { } legacyFile && Text(legacy?["path"]) is { } legacyName && zip.GetEntry(legacyFile) is { } legacyEntry)
                    Extract(legacyEntry, LibraryFile(path, legacyName), true);
                if (zip.GetEntry("data/client.lzma") is { } patch)
                    Extract(patch, temp.Path("client.lzma"), true);
            }
            var baseVersion = Text(profile["minecraft"]) ?? Text(profile["install"]?["minecraft"]) ?? mcVersion;
            version["id"] = versionId;
            version["inheritsFrom"] ??= baseVersion;
            var jsonPath = path.GetVersionJsonPath(versionId);
            Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
            await File.WriteAllTextAsync(jsonPath, version.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            try
            {
                if (profile["libraries"] is JsonArray libraries)
                    await launcher.InstallLibrariesAsync(libraries.Deserialize<List<VersionLibrary>>() ?? []);
                await launcher.InstallAsync(versionId, new Managers.SyncProgress<InstallerProgressChangedEventArgs>(e => onProgress?.Invoke(e.Name)));
                await RunProcessorsAsync(profile, path, installer, baseVersion, temp, onProgress);
            }
            catch
            {
                // a half finished install must not look installed
                try { File.Delete(jsonPath); } catch { }
                throw;
            }
            return versionId;
        }
        private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        private static string LibraryFile(MinecraftPath path, string name) => Downloader.Inside(path.Libraries, VersionRules.MavenPath(name));
        private static JsonObject? ReadJson(ZipArchive zip, string name)
        {
            if (zip.GetEntry(name) is not { } entry) return null;
            using var reader = new StreamReader(entry.Open());
            return JsonNode.Parse(reader.ReadToEnd())?.AsObject();
        }
        private static void Extract(ZipArchiveEntry entry, string dest, bool overwrite)
        {
            if (!overwrite && File.Exists(dest) && new FileInfo(dest).Length == entry.Length) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, true);
        }
        public static Dictionary<string, string> Variables(JsonObject profile, MinecraftPath path, string installer, string baseVersion, InstallerFiles temp)
        {
            var root = temp.Path("root");
            Directory.CreateDirectory(root);
            var variables = new Dictionary<string, string>
            {
                ["{MINECRAFT_JAR}"] = path.GetVersionJarPath(baseVersion),
                ["{MINECRAFT_VERSION}"] = baseVersion,
                ["{LIBRARY_DIR}"] = path.Libraries,
                ["{INSTALLER}"] = installer,
                ["{BINPATCH}"] = temp.Path("client.lzma"),
                ["{SIDE}"] = "client",
                ["{ROOT}"] = root
            };
            using var zip = ZipFile.OpenRead(installer);
            foreach (var (key, data) in profile["data"] as JsonObject ?? new JsonObject())
            {
                var value = Text(data?["client"]) ?? "";
                if (value.StartsWith("[") && value.EndsWith("]"))
                    value = LibraryFile(path, value[1..^1]);
                else if (value.Length > 1 && value.StartsWith("'") && value.EndsWith("'"))
                    value = value[1..^1];
                else if (value.StartsWith("/"))
                {
                    var inside = value.TrimStart('/');
                    value = temp.Path(inside);
                    if (zip.GetEntry(inside) is { } entry) Extract(entry, value, true);
                }
                variables[$"{{{key}}}"] = value;
            }
            return variables;
        }
        public static string Resolve(string value, Dictionary<string, string> variables, MinecraftPath path)
        {
            if (value.StartsWith("[") && value.EndsWith("]")) return LibraryFile(path, value[1..^1]);
            foreach (var (key, replacement) in variables) value = value.Replace(key, replacement);
            return value;
        }
        private static async Task RunProcessorsAsync(JsonObject profile, MinecraftPath path, string installer, string baseVersion, InstallerFiles temp, Action<string>? onProgress)
        {
            if (profile["processors"] is not JsonArray { Count: > 0 } processors) return;
            var variables = Variables(profile, path, installer, baseVersion, temp);
            var java = await Managers.JavaResolver.EnsureAsync(Managers.JavaResolver.RequiredJavaFor(baseVersion), onProgress);
            foreach (var processor in processors.OfType<JsonObject>())
            {
                if (processor["sides"] is JsonArray sides && !sides.Any(side => Text(side) == "client")) continue;
                var outputs = (processor["outputs"] as JsonObject ?? new JsonObject())
                    .Select(o => (File: Resolve(o.Key, variables, path), Hash: Resolve(Text(o.Value) ?? "", variables, path).Trim('\''))).ToList();
                if (outputs.Count > 0 && outputs.All(o => Downloader.IsValid(o.File, o.Hash))) continue;
                var name = Text(processor["jar"])!;
                onProgress?.Invoke($"Forge: {name.Split(':')[1]}");
                var jar = LibraryFile(path, name);
                var classpath = (processor["classpath"] as JsonArray ?? []).Select(c => LibraryFile(path, Text(c)!)).Append(jar);
                var arguments = new List<string> { "-Xmx1g", "-cp", string.Join(Path.PathSeparator.ToString(), classpath), MainClass(jar) };
                arguments.AddRange((processor["args"] as JsonArray ?? []).Select(a => Resolve(Text(a) ?? "", variables, path)));
                await RunJavaAsync(java, arguments, variables["{ROOT}"], TimeSpan.FromMinutes(20));
            }
        }
        public static async Task RunJavaAsync(string java, IEnumerable<string> arguments, string workingDirectory, TimeSpan limit)
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = java,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var argument in arguments) psi.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(psi) ?? throw new Exception($"Could not start {java}");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(limit);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                throw new TimeoutException($"{Path.GetFileName(java)} took too long");
            }
            var lines = $"{await stdout}\n{await stderr}".Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
            if (process.ExitCode != 0)
                throw new Exception($"{Path.GetFileName(java)} exited with {process.ExitCode}\n{string.Join("\n", lines.Skip(Math.Max(0, lines.Count - 15)))}");
        }
        private static string MainClass(string jar)
        {
            using var zip = ZipFile.OpenRead(jar);
            using var reader = new StreamReader((zip.GetEntry("META-INF/MANIFEST.MF") ?? throw new Exception($"No manifest in {jar}")).Open());
            while (reader.ReadLine() is { } line)
                if (line.StartsWith("Main-Class:", StringComparison.OrdinalIgnoreCase))
                    return line["Main-Class:".Length..].Trim();
            throw new Exception($"No Main-Class in {jar}");
        }
    }
    public class NeoForgeInstaller
    {
        private const string NeoForgeMavenBase = "https://maven.neoforged.net/releases/net/neoforged/neoforge";
        private readonly MinecraftLauncher _launcher;
        public NeoForgeInstaller(MinecraftLauncher launcher)
        {
            _launcher = launcher;
        }
        private static void EnsureLauncherProfilesExist(string minecraftDir)
        {
            var profilesPath = Path.Combine(minecraftDir, "launcher_profiles.json");
            if (!File.Exists(profilesPath))
            {
                var emptyProfiles = new JsonObject
                {
                    ["profiles"] = new JsonObject(),
                    ["selectedProfile"] = (JsonNode?)null,
                    ["authenticationDatabase"] = new JsonObject()
                };
                Directory.CreateDirectory(minecraftDir);
                File.WriteAllText(profilesPath, emptyProfiles.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                System.Diagnostics.Debug.WriteLine($"[NeoForge] Created launcher_profiles.json at {profilesPath}");
            }
        }
        public static int NeoForgeJavaMajor(string neoforgeVersion)
        {
            if (neoforgeVersion.StartsWith(NeoForgeVersionLoader.LegacyMcVersion + "-")) return 17;
            var parts = neoforgeVersion.Split('.', '-');
            if (parts.Length >= 2 && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor))
            {
                if (major >= 26) return 25;
                if (major >= 21) return 21;
                if (major == 20 && minor >= 5) return 21;
            }
            return 17;
        }
        public async Task<string> Install(string neoforgeVersion)
        {
            var path = new MinecraftPath(Managers.PlatformPaths.GetMinecraftDir());
            EnsureLauncherProfilesExist(path.BasePath);
            const string legacy = NeoForgeVersionLoader.LegacyMcVersion;
            bool isLegacy = neoforgeVersion.StartsWith(legacy + "-", StringComparison.Ordinal);
            var installerUrl = isLegacy
                ? $"https://maven.neoforged.net/releases/net/neoforged/forge/{neoforgeVersion}/forge-{neoforgeVersion}-installer.jar"
                : $"{NeoForgeMavenBase}/{neoforgeVersion}/neoforge-{neoforgeVersion}-installer.jar";
            var versionId = isLegacy ? $"{legacy}-forge-{neoforgeVersion[(legacy.Length + 1)..]}" : $"neoforge-{neoforgeVersion}";
            using var temp = new InstallerFiles("neoforge");
            var installer = temp.Path("installer.jar");
            await Downloader.GetAsync(installerUrl, installer);
            var java = await Managers.JavaResolver.EnsureAsync(NeoForgeJavaMajor(neoforgeVersion));
            await InstallerProfile.RunJavaAsync(java, ["-jar", installer, "--install-client", path.BasePath], temp.Root, TimeSpan.FromMinutes(20));
            if (!File.Exists(path.GetVersionJsonPath(versionId)))
                throw new Exception($"The NeoForge installer did not create {versionId}");
            await _launcher.InstallAsync(versionId);
            return versionId;
        }
    }
    public class NeoForgeVersionLoader
    {
        public const string LegacyMcVersion = "1.20.1";
        private const string LegacyMavenApi = "https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/forge";
        private const string NeoForgeMavenApi = "https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/neoforge";
        private readonly HttpClient _http;
        public NeoForgeVersionLoader(HttpClient? http = null)
        {
            _http = http ?? new HttpClient();
        }
        public static string? GetVersionPrefix(string mcVersion)
        {
            if (string.IsNullOrWhiteSpace(mcVersion)) return null;
            var parts = mcVersion.Split('.');
            // shifts how many components NeoForge encodes.
            var isLegacyScheme = parts[0] == "1";
            var comps = (isLegacyScheme ? parts.Skip(1) : parts).ToList();
            var target = isLegacyScheme ? 2 : 3;
            if (comps.Count == 0 || comps.Count > target) return null;
            while (comps.Count < target) comps.Add("0");
            if (comps.Any(c => !int.TryParse(c, out _))) return null;
            return string.Join(".", comps) + ".";
        }
        public async Task<List<NeoForgeVersionInfo>> GetNeoForgeVersions(string mcVersion)
        {
            var versions = new List<NeoForgeVersionInfo>();
            try
            {
                if (mcVersion == LegacyMcVersion)
                {
                    var legacyPrefix = $"{LegacyMcVersion}-";
                    var legacyJson = await _http.GetStringAsync(LegacyMavenApi);
                    using var legacyDoc = JsonDocument.Parse(legacyJson);
                    if (legacyDoc.RootElement.TryGetProperty("versions", out var legacyArray))
                    {
                        foreach (var v in legacyArray.EnumerateArray())
                        {
                            var vStr = v.GetString();
                            if (vStr != null && vStr.StartsWith(legacyPrefix))
                            {
                                versions.Add(new NeoForgeVersionInfo
                                {
                                    VersionName = vStr,
                                    MinecraftVersion = mcVersion
                                });
                            }
                        }
                        versions.Reverse();
                    }
                    return versions;
                }

                var prefix = GetVersionPrefix(mcVersion);
                if (prefix == null) return versions;
                var url = NeoForgeMavenApi;
                var json = await _http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("versions", out var versionArray))
                {
                    foreach (var v in versionArray.EnumerateArray())
                    {
                        var vStr = v.GetString();
                        if (vStr != null && vStr.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            versions.Add(new NeoForgeVersionInfo
                            {
                                VersionName = vStr,
                                MinecraftVersion = mcVersion
                            });
                        }
                    }
                    versions.Reverse();
                }
            }
            catch { }
            return versions.OrderByDescending(v => LoaderChoice.IsStable(v.VersionName)).ToList();
        }
    }
    public class NeoForgeVersionInfo
    {
        public string VersionName { get; set; } = "";
        public string MinecraftVersion { get; set; } = "";
    }
}