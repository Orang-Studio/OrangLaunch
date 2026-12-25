using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace OrangLauncher.Backend
{
    public class InstallerProgressChangedEventArgs
    {
        public string Name { get; set; } = "";
        public int ProgressedTasks { get; set; }
        public int TotalTasks { get; set; }
    }
    public class ByteProgress
    {
        public long DownloadedBytes { get; set; }
        public long TotalBytes { get; set; }
    }
    public class MinecraftLauncher
    {
        private const string ManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        private const int MaxRam32Bit = 1024;
        private const string ResourcesUrl = "https://resources.download.minecraft.net/";
        private const string LibrariesUrl = "https://libraries.minecraft.net/";
        private static readonly HttpClient Http = new()
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
        private readonly MinecraftPath _path;
        public MinecraftLauncher(MinecraftPath path)
        {
            _path = path;
            _path.CreateDirectories();
        }
        public MinecraftLauncher() : this(new MinecraftPath()) { }
        public string LwjglVersion { get; set; } = "";
        public string LwjglFolder { get; set; } = "";
        private async Task<VersionMeta> MergeAsync(VersionMeta meta)
        {
            meta = await MergeInheritanceAsync(meta);
            if (meta.Libraries == null) return meta;
            if (Directory.Exists(LwjglFolder))
                meta.Libraries = meta.Libraries.Where(lib => !LwjglVersions.IsLwjgl(lib) && !LwjglVersions.IsLwjgl2(lib)).ToList();
            else if (LwjglVersion.Length > 0 && !meta.Libraries.Any(LwjglVersions.IsLwjgl2))
                meta.Libraries = [.. meta.Libraries.Where(lib => !LwjglVersions.IsLwjgl(lib)), .. await LwjglVersions.LibrariesAsync(LwjglVersion, _path.Libraries)];
            return meta;
        }
        public async Task<List<VersionManifestEntry>> GetAllVersionsAsync()
        {
            var json = await Http.GetStringAsync(ManifestUrl);
            var manifest = JsonSerializer.Deserialize<VersionManifest>(json);
            return manifest?.Versions ?? new List<VersionManifestEntry>();
        }
        public async Task InstallAsync(
            string versionId,
            IProgress<InstallerProgressChangedEventArgs>? fileProgress = null,
            IProgress<ByteProgress>? byteProgress = null,
            CancellationToken ct = default)
        {
            fileProgress?.Report(new InstallerProgressChangedEventArgs { Name = $"Resolving {versionId}..." });
            var meta = await GetVersionMetaAsync(versionId);
            if (meta == null)
                throw new Exception($"Version {versionId} not found");
            if (!string.IsNullOrEmpty(meta.InheritsFrom))
            {
                fileProgress?.Report(new InstallerProgressChangedEventArgs { Name = $"Installing base version {meta.InheritsFrom}..." });
                await InstallAsync(meta.InheritsFrom, fileProgress, byteProgress, ct);
            }
            meta = await MergeAsync(meta);
            int totalTasks = 1 + (meta.Libraries?.Count ?? 0) + 1;
            int done = 0;
            if (meta.Downloads?.Client != null)
            {
                var jarPath = _path.GetVersionJarPath(GetJarVersionId(meta, versionId));
                Directory.CreateDirectory(Path.GetDirectoryName(jarPath)!);
                fileProgress?.Report(new InstallerProgressChangedEventArgs
                { Name = $"Downloading {versionId}.jar", ProgressedTasks = done, TotalTasks = totalTasks });
                await Downloader.IfMissingAsync(jarPath, meta.Downloads.Client.Url, meta.Downloads.Client.Sha1, meta.Downloads.Client.Size, ct);
                done++;
            }
            if (meta.Libraries != null)
            {
                int before = done;
                await RunParallelAsync(meta.Libraries.Where(IsLibraryAllowed), 16, async lib =>
                {
                    await DownloadLibraryAsync(lib, ct);
                    await DownloadNativesAsync(lib, ct);
                    fileProgress?.Report(new InstallerProgressChangedEventArgs
                    { Name = $"Library: {lib.Name}", ProgressedTasks = Interlocked.Increment(ref done), TotalTasks = totalTasks });
                }, ct);
                done = before + meta.Libraries.Count;
            }
            if (meta.AssetIndex != null)
            {
                fileProgress?.Report(new InstallerProgressChangedEventArgs
                { Name = "Downloading assets...", ProgressedTasks = done, TotalTasks = totalTasks });
                await DownloadAssetsAsync(meta.AssetIndex, ct);
                done++;
            }
            if (meta.Logging != null && meta.Logging.TryGetValue("client", out var logCfg) && logCfg.File != null)
            {
                var logDir = Path.Combine(_path.Assets, "log_configs");
                Directory.CreateDirectory(logDir);
                var logFile = Path.Combine(logDir, logCfg.File.Id ?? "client.xml");
                if (logCfg.File.Url != null)
                    await Downloader.IfMissingAsync(logFile, logCfg.File.Url, logCfg.File.Sha1, logCfg.File.Size, ct);
            }
            fileProgress?.Report(new InstallerProgressChangedEventArgs
            { Name = "Done", ProgressedTasks = totalTasks, TotalTasks = totalTasks });
        }
        public async Task<Process> BuildProcessAsync(string versionId, MLaunchOption options)
        {
            var meta = await GetVersionMetaAsync(versionId);
            if (meta == null)
                throw new Exception($"Version meta not found for {versionId}");
            meta = await MergeAsync(meta);
            string effectiveGameDir = options.GameDirectory ?? _path.BasePath;
            Directory.CreateDirectory(effectiveGameDir);
            string javaPath = options.JavaPath ?? FindJava(meta.JavaVersion?.MajorVersion ?? 17);
            var effectiveOptions = options;
            if (Is32BitJava(javaPath) && options.MaximumRamMb > MaxRam32Bit)
            {
                effectiveOptions = new MLaunchOption
                {
                    Session = options.Session,
                    MaximumRamMb = MaxRam32Bit,
                    MinimumRamMb = Math.Min(256, options.MinimumRamMb),
                    JavaPath = options.JavaPath,
                    GameDirectory = options.GameDirectory,
                    GameLauncherName = options.GameLauncherName,
                    GameLauncherVersion = options.GameLauncherVersion,
                    VersionType = options.VersionType,
                    ScreenWidth = options.ScreenWidth,
                    ScreenHeight = options.ScreenHeight,
                    Fullscreen = options.Fullscreen,
                    Demo = options.Demo,
                    QuickPlayMultiplayer = options.QuickPlayMultiplayer,
                    DisableServerBlacklist = options.DisableServerBlacklist,
                    Log = options.Log,
                    ExtraJvmArguments = options.ExtraJvmArguments,
                    ExtraGameArguments = options.ExtraGameArguments
                };
                Debug.WriteLine($"[Launch] 32-bit JVM detected, capping RAM to {MaxRam32Bit}MB");
            }
            string classpath = BuildClasspath(meta, versionId, effectiveOptions);
            string nativesDir = ExtractNatives(meta, versionId);
            var gameArgs = BuildGameArguments(meta, versionId, effectiveOptions, nativesDir, effectiveGameDir);
            var jvmArgs = BuildJvmArguments(meta, versionId, effectiveOptions, classpath, nativesDir);
            var psi = new ProcessStartInfo
            {
                FileName = javaPath,
                WorkingDirectory = effectiveGameDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = false
            };
            foreach (var a in jvmArgs) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add(meta.MainClass);
            foreach (var a in gameArgs) psi.ArgumentList.Add(a);
            return new Process { StartInfo = psi };
        }
        public static bool Is32BitJava(string javaPath)
        {
            try
            {
                var lower = javaPath.ToLowerInvariant();
                if (lower.Contains("x86") || lower.Contains("i386") || lower.Contains("x86-32") ||
                    lower.Contains("jre_x86") || lower.Contains("jre-x86"))
                    return true;
                if (File.Exists(javaPath))
                {
                    using var fs = new FileStream(javaPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var br = new BinaryReader(fs);
                    if (br.ReadUInt16() != 0x5A4D) return false;
                    fs.Seek(60, SeekOrigin.Begin);
                    int peOffset = br.ReadInt32();
                    fs.Seek(peOffset, SeekOrigin.Begin);
                    if (br.ReadUInt32() != 0x00004550) return false;
                    ushort machine = br.ReadUInt16();
                    return machine == 0x014C;
                }
            }
            catch { }
            return false;
        }
        public async Task<VersionMeta?> GetVersionMetaAsync(string versionId)
        {
            var localPath = _path.GetVersionJsonPath(versionId);
            if (File.Exists(localPath))
            {
                var json = await File.ReadAllTextAsync(localPath);
                return JsonSerializer.Deserialize<VersionMeta>(json);
            }
            var versionDir = _path.GetVersionDir(versionId);
            if (Directory.Exists(versionDir))
            {
                var jsonFiles = Directory.GetFiles(versionDir, "*.json");
                if (jsonFiles.Length > 0)
                {
                    var json = await File.ReadAllTextAsync(jsonFiles[0]);
                    return JsonSerializer.Deserialize<VersionMeta>(json);
                }
            }
            var manifestJson = await Http.GetStringAsync(ManifestUrl);
            var manifest = JsonSerializer.Deserialize<VersionManifest>(manifestJson);
            var entry = manifest?.Versions?.FirstOrDefault(v =>
                v.Id.Equals(versionId, StringComparison.OrdinalIgnoreCase));
            if (entry == null) return null;
            var versionJson = await Http.GetStringAsync(entry.Url);
            Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
            await File.WriteAllTextAsync(localPath, versionJson);
            return JsonSerializer.Deserialize<VersionMeta>(versionJson);
        }
        private async Task<VersionMeta> MergeInheritanceAsync(VersionMeta meta)
        {
            if (string.IsNullOrEmpty(meta.InheritsFrom))
                return meta;
            var parent = await GetVersionMetaAsync(meta.InheritsFrom);
            if (parent == null)
                throw new Exception($"Cannot resolve parent version: {meta.InheritsFrom}");
            parent = await MergeInheritanceAsync(parent);
            if (string.IsNullOrEmpty(meta.MainClass))
                meta.MainClass = parent.MainClass;
            if (meta.Downloads == null)
                meta.Downloads = parent.Downloads;
            if (meta.AssetIndex == null)
                meta.AssetIndex = parent.AssetIndex;
            if (string.IsNullOrEmpty(meta.Assets))
                meta.Assets = parent.Assets;
            if (meta.JavaVersion == null)
                meta.JavaVersion = parent.JavaVersion;
            if (meta.Arguments == null && meta.MinecraftArguments == null)
            {
                meta.Arguments = parent.Arguments;
                meta.MinecraftArguments = parent.MinecraftArguments;
            }
            else if (meta.Arguments != null && parent.Arguments != null)
            {
                meta.Arguments.Jvm = [.. parent.Arguments.Jvm ?? [], .. meta.Arguments.Jvm ?? []];
                meta.Arguments.Game = [.. parent.Arguments.Game ?? [], .. meta.Arguments.Game ?? []];
            }
            if (meta.Logging == null)
                meta.Logging = parent.Logging;
            meta.Libraries = VersionRules.MergeLibraries(meta.Libraries, parent.Libraries);
            if (string.IsNullOrEmpty(meta.Jar))
                meta.Jar = !string.IsNullOrEmpty(parent.Jar) ? parent.Jar : meta.InheritsFrom;
            meta.InheritsFrom = null;
            return meta;
        }
        public Task InstallLibrariesAsync(IEnumerable<VersionLibrary> libraries, CancellationToken ct = default)
            => RunParallelAsync(libraries.Where(IsLibraryAllowed), 16, lib => DownloadLibraryAsync(lib, ct), ct);
        private static readonly string[] LibraryMirrors =
        [
            LibrariesUrl.TrimEnd('/'),
            "https://maven.fabricmc.net",
            "https://maven.quiltmc.org/repository/release",
            "https://maven.minecraftforge.net",
            "https://maven.neoforged.net/releases",
        ];
        private async Task DownloadLibraryAsync(VersionLibrary lib, CancellationToken ct)
        {
            var artifact = lib.Downloads?.Artifact;
            if (artifact != null && !string.IsNullOrEmpty(artifact.Path) && !string.IsNullOrEmpty(artifact.Url))
                await Downloader.IfMissingAsync(Downloader.Inside(_path.Libraries, artifact.Path), artifact.Url, artifact.Sha1, artifact.Size, ct);
            else if (artifact == null && lib.Natives is not { Count: > 0 })
                await DownloadFromMavenAsync(lib.Name, lib.Url, null, ct);
        }
        private async Task DownloadFromMavenAsync(string name, string? baseUrl, string? sha1, CancellationToken ct)
        {
            if (name.Split(':').Length < 3) return;
            var path = VersionRules.MavenPath(name);
            var dest = Downloader.Inside(_path.Libraries, path);
            if (Downloader.IsValid(dest, sha1)) return;
            var bases = string.IsNullOrEmpty(baseUrl) ? LibraryMirrors : LibraryMirrors.Prepend(baseUrl!.TrimEnd('/'));
            foreach (var mirror in bases.Distinct())
            {
                try
                {
                    await Downloader.GetAsync($"{mirror}/{path}", dest, sha1, ct: ct);
                    return;
                }
                catch (Exception) when (!ct.IsCancellationRequested) { }
            }
            Debug.WriteLine($"[WARN] Could not download library: {name}");
        }
        private static string? NativeClassifier(VersionLibrary lib)
        {
            if (lib.Natives == null || !lib.Natives.TryGetValue("windows", out var classifier)) return null;
            return classifier.Replace("${arch}", RuntimeInformation.OSArchitecture == Architecture.X86 ? "32" : "64");
        }
        private string? NativeJarPath(VersionLibrary lib)
        {
            if (NativeClassifier(lib) is not { } classifier) return null;
            if (lib.Downloads?.Classifiers != null && lib.Downloads.Classifiers.TryGetValue(classifier, out var artifact) && !string.IsNullOrEmpty(artifact.Path))
                return Downloader.Inside(_path.Libraries, artifact.Path!);
            return ResolveLibraryPath($"{lib.Name}:{classifier}");
        }
        private async Task DownloadNativesAsync(VersionLibrary lib, CancellationToken ct)
        {
            if (NativeClassifier(lib) is not { } classifier) return;
            if (lib.Downloads?.Classifiers != null && lib.Downloads.Classifiers.TryGetValue(classifier, out var artifact) &&
                !string.IsNullOrEmpty(artifact.Path) && !string.IsNullOrEmpty(artifact.Url))
                await Downloader.IfMissingAsync(Downloader.Inside(_path.Libraries, artifact.Path!), artifact.Url!, artifact.Sha1, artifact.Size, ct);
            else if (lib.Downloads == null)
                await DownloadFromMavenAsync($"{lib.Name}:{classifier}", lib.Url, null, ct);
        }
        private static async Task RunParallelAsync<T>(IEnumerable<T> items, int limit, Func<T, Task> work, CancellationToken ct)
        {
            using var slots = new SemaphoreSlim(limit);
            await Task.WhenAll(items.Select(item => Task.Run(async () =>
            {
                await slots.WaitAsync(ct);
                try { await work(item); }
                finally { slots.Release(); }
            }, ct)).ToList());
        }
        private string ResolveGameAssets(VersionMeta meta, string gameDir)
        {
            var id = meta.AssetIndex?.Id ?? meta.Assets ?? "legacy";
            try
            {
                var indexPath = Path.Combine(_path.AssetsIndexes, $"{id}.json");
                if (File.Exists(indexPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(indexPath));
                    if (doc.RootElement.TryGetProperty("map_to_resources", out var m) && m.ValueKind == JsonValueKind.True)
                        return Path.Combine(gameDir, "resources");
                }
            }
            catch { }
            return Path.Combine(_path.Assets, "virtual", id);
        }
        public async Task PrepareLegacyAssetsAsync(string versionId, string gameDir)
        {
            try
            {
                var meta = await GetVersionMetaAsync(versionId);
                if (meta == null) return;
                meta = await MergeInheritanceAsync(meta);
                var id = meta.AssetIndex?.Id ?? meta.Assets;
                if (string.IsNullOrEmpty(id)) return;
                var indexPath = Path.Combine(_path.AssetsIndexes, $"{id}.json");
                if (!File.Exists(indexPath)) return;
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(indexPath));
                var root = doc.RootElement;
                bool isVirtual = root.TryGetProperty("virtual", out var v) && v.ValueKind == JsonValueKind.True;
                bool toResources = root.TryGetProperty("map_to_resources", out var r) && r.ValueKind == JsonValueKind.True;
                if (!isVirtual && !toResources) return;
                if (!root.TryGetProperty("objects", out var objects)) return;
                var targetRoot = toResources ? Path.Combine(gameDir, "resources") : Path.Combine(_path.Assets, "virtual", id);
                foreach (var obj in objects.EnumerateObject())
                {
                    var hash = obj.Value.GetProperty("hash").GetString();
                    if (string.IsNullOrEmpty(hash)) continue;
                    var src = Path.Combine(_path.AssetsObjects, hash[..2], hash);
                    var dest = Path.Combine(targetRoot, obj.Name.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(dest) || !File.Exists(src)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(src, dest, true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WARN] Legacy assets: {ex.Message}");
            }
        }
        private async Task DownloadAssetsAsync(AssetIndexInfo indexInfo, CancellationToken ct)
        {
            var indexPath = Path.Combine(_path.AssetsIndexes, $"{indexInfo.Id}.json");
            await Downloader.IfMissingAsync(indexPath, indexInfo.Url, indexInfo.Sha1, indexInfo.Size, ct);
            var indexJson = await File.ReadAllTextAsync(indexPath, ct);
            var assetIndex = JsonSerializer.Deserialize<AssetIndex>(indexJson);
            if (assetIndex?.Objects == null) return;
            var objects = assetIndex.Objects.Values.Where(o => o.Hash.Length > 2).GroupBy(o => o.Hash).Select(g => g.First());
            await RunParallelAsync(objects, 32, async obj =>
            {
                var name = $"{obj.Hash[..2]}/{obj.Hash}";
                var dest = Downloader.Inside(_path.AssetsObjects, name);
                if (!Downloader.IsValid(dest, null, obj.Size))
                    await Downloader.GetAsync(ResourcesUrl + name, dest, obj.Hash, ct: ct);
            }, ct);
        }
        private string ExtractNatives(VersionMeta meta, string versionId)
        {
            var nativesDir = _path.GetNativesDir(versionId) + (LwjglVersion.Length > 0 ? $"-lwjgl-{LwjglVersion}" : "");
            Directory.CreateDirectory(nativesDir);
            if (meta.Libraries == null) return nativesDir;
            foreach (var lib in meta.Libraries)
            {
                if (!IsLibraryAllowed(lib) || NativeJarPath(lib) is not { } jarPath || !File.Exists(jarPath)) continue;
                try
                {
                    using var zip = System.IO.Compression.ZipFile.OpenRead(jarPath);
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.StartsWith("META-INF")) continue;
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        if (lib.Extract?.Exclude?.Any(x => entry.FullName.StartsWith(x, StringComparison.Ordinal)) == true) continue;
                        var dest = Path.Combine(nativesDir, entry.Name);
                        if (!File.Exists(dest) || new FileInfo(dest).Length != entry.Length)
                        {
                            entry.ExtractToFile(dest, true);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[WARN] Failed to extract natives from {jarPath}: {ex.Message}");
                }
            }
            return nativesDir;
        }
        private static string GetJarVersionId(VersionMeta meta, string versionId)
            => !string.IsNullOrEmpty(meta.Jar) ? meta.Jar
             : !string.IsNullOrEmpty(meta.InheritsFrom) ? meta.InheritsFrom
             : versionId;
        private const string BlocklistService = "META-INF/services/com.mojang.blocklist.BlockListSupplier";
        private static bool ProvidesBlocklist(string jarPath)
        {
            try
            {
                using var zip = System.IO.Compression.ZipFile.OpenRead(jarPath);
                return zip.GetEntry(BlocklistService) != null;
            }
            catch { return false; }
        }
        private string BuildClasspath(VersionMeta meta, string versionId, MLaunchOption? options = null)
        {
            var separator = Path.PathSeparator.ToString();
            var entries = new List<string>();
            if (meta.Libraries != null)
            {
                foreach (var lib in meta.Libraries)
                {
                    if (!IsLibraryAllowed(lib)) continue;
                    string? libPath = null;
                    if (lib.Downloads?.Artifact?.Path != null)
                    {
                        libPath = Path.Combine(_path.Libraries,
                            lib.Downloads.Artifact.Path.Replace('/', Path.DirectorySeparatorChar));
                    }
                    else if (!string.IsNullOrEmpty(lib.Name))
                    {
                        libPath = ResolveLibraryPath(lib.Name);
                    }
                    if (libPath != null && File.Exists(libPath) && !entries.Contains(libPath))
                    {
                        if (options?.DisableServerBlacklist == true &&
                            Path.GetFileName(libPath).StartsWith("patchy-", StringComparison.OrdinalIgnoreCase) &&
                            ProvidesBlocklist(libPath))
                        {
                            options.Log?.Invoke($"[ServerBlocklist] Removed the blocked-server list provider from the classpath ({Path.GetFileName(libPath)})");
                            continue;
                        }
                        entries.Add(libPath);
                    }
                }
            }
            if (Directory.Exists(LwjglFolder)) entries.AddRange(Directory.GetFiles(LwjglFolder, "*.jar"));
            // must agree with GetJarVersionId
            var clientJar = _path.GetVersionJarPath(GetJarVersionId(meta, versionId));
            if (File.Exists(clientJar) && !entries.Contains(clientJar))
                entries.Add(clientJar);
            return string.Join(separator, entries);
        }
        private string? ResolveLibraryPath(string mavenName)
            => mavenName.Split(':').Length < 3 ? null : Downloader.Inside(_path.Libraries, VersionRules.MavenPath(mavenName));
        private List<string> BuildGameArguments(VersionMeta meta, string versionId, MLaunchOption options, string nativesDir, string effectiveGameDir)
        {
            var args = new List<string>();
            var session = options.Session ?? MSession.CreateOffline("Player");
            var replacements = new Dictionary<string, string>
            {
                {"${auth_player_name}", session.Username},
                {"${version_name}", versionId},
                {"${game_directory}", effectiveGameDir},
                {"${assets_root}", _path.Assets},
                {"${assets_index_name}", meta.AssetIndex?.Id ?? meta.Assets ?? versionId},
                {"${auth_uuid}", session.Uuid.Replace("-", "")},
                {"${auth_access_token}", session.AccessToken},
                {"${clientid}", ""},
                {"${auth_xuid}", ""},
                {"${user_type}", string.IsNullOrEmpty(session.AccessToken) || session.AccessToken == "0" ? "legacy" : "msa"},
                {"${version_type}", options.VersionType ?? meta.Type ?? "release"},
                {"${user_properties}", "{}"},
                {"${resolution_width}", (options.ScreenWidth ?? 854).ToString()},
                {"${resolution_height}", (options.ScreenHeight ?? 480).ToString()},
                {"${launcher_name}", options.GameLauncherName ?? "OrangLauncher"},
                {"${launcher_version}", options.GameLauncherVersion ?? "1.0"},
                {"${quickPlayPath}", ""},
                {"${quickPlaySingleplayer}", ""},
                {"${quickPlayMultiplayer}", options.QuickPlayMultiplayer ?? ""},
                {"${quickPlayRealms}", ""},
                {"${auth_session}", session.AccessToken},
                {"${game_assets}", ResolveGameAssets(meta, effectiveGameDir)},
                {"${auth_legacy_token}", session.AccessToken},
            };
            bool hasQuickPlay = !string.IsNullOrEmpty(options.QuickPlayMultiplayer);
            bool metaSupportsQuickPlay = meta.Arguments?.Game != null &&
                meta.Arguments.Game.Any(a => a is JsonElement e && e.ValueKind == JsonValueKind.Object && e.GetRawText().Contains("quickPlayMultiplayer"));
            bool customResolution = options.ScreenWidth.HasValue && options.ScreenHeight.HasValue;
            var activeFeatures = new Dictionary<string, bool>
            {
                ["has_custom_resolution"] = customResolution,
                ["is_demo_user"] = options.Demo,
                ["is_quick_play_path"] = false,
                ["is_quick_play_singleplayer"] = false,
                ["is_quick_play_multiplayer"] = hasQuickPlay && metaSupportsQuickPlay,
                ["is_quick_play_realms"] = false,
            };
            if (meta.Arguments?.Game != null)
            {
                foreach (var value in VersionRules.Expand(meta.Arguments.Game, activeFeatures))
                    args.Add(ReplaceTemplates(value, replacements));
            }
            else if (!string.IsNullOrEmpty(meta.MinecraftArguments))
            {
                var parts = meta.MinecraftArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    args.Add(ReplaceTemplates(part, replacements));
                }
                if (options.Demo) args.Add("--demo");
                if (customResolution)
                {
                    args.Add("--width"); args.Add(options.ScreenWidth!.Value.ToString());
                    args.Add("--height"); args.Add(options.ScreenHeight!.Value.ToString());
                }
            }
            if (hasQuickPlay && !metaSupportsQuickPlay)
            {
                var host = options.QuickPlayMultiplayer!;
                var port = "25565";
                var colon = host.LastIndexOf(':');
                if (colon > 0 && int.TryParse(host[(colon + 1)..], out _))
                {
                    port = host[(colon + 1)..];
                    host = host[..colon];
                }
                args.Add("--server"); args.Add(host);
                args.Add("--port"); args.Add(port);
            }
            if (options.ExtraGameArguments != null)
            {
                foreach (var arg in options.ExtraGameArguments)
                    args.Add(arg.Value);
            }
            return args;
        }
        private List<string> BuildJvmArguments(VersionMeta meta, string versionId, MLaunchOption options, string classpath, string nativesDir)
        {
            var args = new List<string>();
            args.Add($"-Xms{options.MinimumRamMb}m");
            args.Add($"-Xmx{options.MaximumRamMb}m");
            if (options.ExtraJvmArguments != null)
            {
                foreach (var arg in options.ExtraJvmArguments)
                    args.Add(arg.Value);
            }
            var replacements = new Dictionary<string, string>
            {
                {"${natives_directory}", nativesDir},
                {"${launcher_name}", options.GameLauncherName ?? "OrangLauncher"},
                {"${launcher_version}", options.GameLauncherVersion ?? "1.0"},
                {"${classpath}", classpath},
                {"${classpath_separator}", Path.PathSeparator.ToString()},
                {"${library_directory}", _path.Libraries},
                {"${primary_jar}", _path.GetVersionJarPath(GetJarVersionId(meta, versionId))},
                {"${version_name}", GetJarVersionId(meta, versionId)},
            };
            if (meta.Arguments?.Jvm is { Count: > 0 })
            {
                foreach (var value in VersionRules.Expand(meta.Arguments.Jvm))
                    args.Add(ReplaceTemplates(value, replacements));
            }
            else
            {
                args.Add($"-Djava.library.path={nativesDir}");
                args.Add("-cp");
                args.Add(classpath);
            }
            if (meta.Logging != null && meta.Logging.TryGetValue("client", out var logCfg))
            {
                if (logCfg.File != null && logCfg.Argument != null)
                {
                    var logFile = Path.Combine(_path.Assets, "log_configs", logCfg.File.Id ?? "client.xml");
                    if (File.Exists(logFile))
                    {
                        args.Add(logCfg.Argument.Replace("${path}", logFile));
                    }
                }
            }
            return args;
        }
        public static string FindJava(int majorVersion = 17)
        {
            var resolved = Managers.JavaResolver.Find(majorVersion);
            if (resolved != null) return resolved;
            var managedJava = Managers.JavaManager.GetJavaPath(majorVersion);
            if (!string.IsNullOrEmpty(managedJava) && File.Exists(managedJava))
                return managedJava;
            try
            {
                var javaInstallDir = Managers.JavaManager.GetJavaInstallDir();
                if (Directory.Exists(javaInstallDir))
                {
                    var installedVersions = Directory.GetDirectories(javaInstallDir)
                        .Select(d => Path.GetFileName(d))
                        .Where(n => n != null && n.StartsWith("java-"))
                        .Select(n => new string(n!["java-".Length..].TakeWhile(char.IsDigit).ToArray()))
                        .Select(s => int.TryParse(s, out var v) ? v : 0)
                        .Where(v => v >= majorVersion)
                        .Distinct()
                        .OrderBy(v => v);
                    foreach (var ver in installedVersions)
                    {
                        managedJava = Managers.JavaManager.GetJavaPath(ver);
                        if (!string.IsNullOrEmpty(managedJava) && File.Exists(managedJava))
                            return managedJava;
                    }
                }
            }
            catch { }
            var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(javaHome))
            {
                var javawPath = Path.Combine(javaHome, "bin", "javaw.exe");
                var javaPath = Path.Combine(javaHome, "bin", "java.exe");
                if (File.Exists(javawPath)) return javawPath;
                if (File.Exists(javaPath)) return javaPath;
            }
            var mcRuntime = Path.Combine(MinecraftPath.GetDefaultPath(), "runtime");
            if (Directory.Exists(mcRuntime))
            {
                var componentName = majorVersion >= 21 ? "java-runtime-delta"
                    : majorVersion >= 17 ? "java-runtime-gamma"
                    : majorVersion >= 16 ? "java-runtime-beta"
                    : "java-runtime-alpha";
                var searchPaths = new[]
                {
                    Path.Combine(mcRuntime, componentName, "windows-x64", componentName, "bin", "javaw.exe"),
                    Path.Combine(mcRuntime, componentName, "windows-x86", componentName, "bin", "javaw.exe"),
                    Path.Combine(mcRuntime, "java-runtime-gamma", "windows-x64", "java-runtime-gamma", "bin", "javaw.exe"),
                    Path.Combine(mcRuntime, "java-runtime-beta", "windows-x64", "java-runtime-beta", "bin", "javaw.exe"),
                };
                foreach (var p in searchPaths)
                    if (File.Exists(p)) return p;
                try
                {
                    foreach (var component in Directory.GetDirectories(mcRuntime))
                    {
                        var javaExe = Directory.GetFiles(component, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault();
                        if (javaExe != null) return javaExe;
                    }
                }
                catch { }
            }
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var commonDirs = new[]
            {
                Path.Combine(programFiles, "Java"),
                Path.Combine(programFilesX86, "Java"),
                Path.Combine(programFiles, "Eclipse Adoptium"),
                Path.Combine(programFiles, "AdoptOpenJDK"),
                Path.Combine(programFiles, "Zulu"),
                Path.Combine(programFiles, "Microsoft"),
                Path.Combine(localAppData, "Programs", "Eclipse Adoptium"),
            };
            foreach (var dir in commonDirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var javaDir in Directory.GetDirectories(dir).OrderByDescending(d => d))
                    {
                        var javaw = Path.Combine(javaDir, "bin", "javaw.exe");
                        if (File.Exists(javaw)) return javaw;
                    }
                }
                catch { }
            }
            var pathDirs = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? Array.Empty<string>();
            foreach (var dir in pathDirs)
            {
                var javaw = Path.Combine(dir, "javaw.exe");
                if (File.Exists(javaw)) return javaw;
                var java = Path.Combine(dir, "java.exe");
                if (File.Exists(java)) return java;
            }
            return "javaw.exe";
        }
        private static bool IsLibraryAllowed(VersionLibrary lib)
            => lib.Rules is not { ValueKind: JsonValueKind.Array } rules || rules.GetArrayLength() == 0 || VersionRules.Allows(rules);
        private static string ReplaceTemplates(string template, Dictionary<string, string> replacements)
        {
            foreach (var (key, value) in replacements)
            {
                template = template.Replace(key, value);
            }
            return template;
        }
        public static string FormatCommandLine(ProcessStartInfo psi)
        {
            static string Q(string a) => a.Length == 0 ? "\"\"" : (a.Contains(' ') || a.Contains('"') ? "\"" + a.Replace("\"", "\\\"") + "\"" : a);
            return string.Join(" ", new[] { psi.FileName }.Concat(psi.ArgumentList).Select(Q));
        }
    }
}
