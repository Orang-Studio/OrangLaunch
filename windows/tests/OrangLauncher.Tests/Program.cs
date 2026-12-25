using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OrangLauncher.Backend;
using OrangLauncher.Managers;
using OrangLauncher.Models;

var failed = 0;
var passed = 0;
void Same<T>(T actual, T expected, [CallerLineNumber] int line = 0)
{
    if (EqualityComparer<T>.Default.Equals(actual, expected)) { passed++; return; }
    failed++;
    Console.WriteLine($"line {line}: got {actual}, wanted {expected}");
}
void True(bool value, [CallerLineNumber] int line = 0) => Same(value, true, line);
void Throws<T>(Action action, [CallerLineNumber] int line = 0) where T : Exception
{
    try { action(); }
    catch (T) { passed++; return; }
    Same("no error", typeof(T).Name, line);
}
static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

var windows7 = new Version(6, 1, 7601);
var windows10 = new Version(10, 0, 19045);

// which Java a game version needs
Same(JavaResolver.RequiredJavaFor("1.8.9"), 8);
Same(JavaResolver.RequiredJavaFor("1.16.5"), 8);
Same(JavaResolver.RequiredJavaFor("1.17.1"), 16);
Same(JavaResolver.RequiredJavaFor("1.20.4"), 17);
Same(JavaResolver.RequiredJavaFor("1.20.5"), 21);
Same(JavaResolver.RequiredJavaFor("1.21.11"), 21);
Same(JavaResolver.RequiredJavaFor("26.1"), 25);
Same(JavaResolver.DownloadableMajor(16), 17);
Same(JavaResolver.DownloadableMajor(26), 27);

// which games can run where
True(JavaResolver.WhyUnsupported("1.21.11", 21, windows7, false) == null);
True(JavaResolver.WhyUnsupported("26.1", 25, windows7, true) == null);
True(JavaResolver.WhyUnsupported("26.1", 25, windows7, false)!.Contains("64-bit"));
True(JavaResolver.WhyUnsupported("30.1", 27, windows7, true)!.Contains("Windows 10"));
True(JavaResolver.WhyUnsupported("30.1", 27, windows10, true) == null);
// VxKex only for 26.x on 64-bit Windows 7 and only for our own Java
True(VxKex.IsNeeded(25, windows7, true));
True(!VxKex.IsNeeded(21, windows7, true));
True(!VxKex.IsNeeded(25, windows7, false));
True(!VxKex.IsNeeded(25, new Version(6, 3, 9600), true));
True(!VxKex.IsNeeded(25, windows10, true));
var javaDir = Path.Combine(Path.GetTempPath(), "java");
True(VxKex.MayChange(Path.Combine(javaDir, "java-25-x64", "bin", "javaw.exe"), javaDir));
True(!VxKex.MayChange(Path.Combine(javaDir + "-own", "bin", "javaw.exe"), javaDir));
True(!VxKex.MayChange(Path.Combine(javaDir, "..", "bin", "javaw.exe"), javaDir));
True(VxKex.IsKexSwitch(0x100, "other.dll KexDll.dll"));
True(!VxKex.IsKexSwitch(0, "kexdll.dll"));
True(!VxKex.IsKexSwitch(0x100, null));
True(!VxKex.RunHelper(["pack.mrpack"]));
// servers that Windows 7 cannot talk to
True(WebHandler.NeedsOwnTls(new Uri("https://mediafilez.forgecdn.net/files/1")));
True(!WebHandler.NeedsOwnTls(new Uri("https://notforgecdn.net/files/1")));
True(WebHandler.NeedsOwnTls(new Uri("https://cdn.modrinth.com/data")));
True(!WebHandler.NeedsOwnTls(new Uri("https://api.modrinth.com/v2")));
Same(string.Join(",", JavaReleases.MajorsFor(windows7)), "8,17,21,25");
Same(string.Join(",", JavaReleases.MajorsFor(windows10)), "8,17,21,25,27");
True(JavaReleases.Exists(21, JavaArchitecture.X86));
True(!JavaReleases.Exists(25, JavaArchitecture.X86));

// Java version text
Same(JavaReleases.Parse("1.8.0_482"), new Version(8, 0, 482, 0));
Same(JavaReleases.Parse("8u482+9"), new Version(8, 0, 482, 0));
Same(JavaReleases.Parse("21.0.13.1+2"), new Version(21, 0, 13, 1));
Same(JavaReleases.Parse("25"), new Version(25, 0, 0, 0));
True(JavaReleases.Parse("none") == null);
True(JavaReleases.IsVulnerable(new Version(21, 0, 13, 0)));
True(!JavaReleases.IsVulnerable(new Version(21, 0, 13, 1)));
True(JavaReleases.IsVulnerable(new Version(22, 0, 9, 9)));
True(!JavaReleases.IsVulnerable(new Version(8, 0, 402, 0)));
var sha1 = new string('a', 40);
var builds = $$"""[{"version":"21.0.13+12","downloadUrl":"https://a/old.zip","sha1":"{{sha1}}"},{"version":"21.0.13.1+2","downloadUrl":"https://a/new.zip","sha1":"{{sha1}}"},{"version":"21.0.99","downloadUrl":"https://a/bad.zip","sha1":""}]""";
Same(JavaReleases.ParseLiberica(builds)!.Url, "https://a/new.zip");
True(JavaReleases.ParseLiberica("[]") == null);

// rules in version files
True(VersionRules.Allows(Json("""[{"action":"allow"}]""")));
True(!VersionRules.Allows(Json("""[{"action":"allow","os":{"name":"osx"}}]""")));
True(!VersionRules.Allows(Json("""[{"action":"allow"},{"action":"disallow","os":{"name":"windows"}}]""")));
True(!VersionRules.Allows(Json("""[{"action":"allow","os":{"name":"windows-arm64"}}]""")));
True(VersionRules.Allows(Json("""[{"action":"allow","os":{"arch":"x86"}}]"""), arch: "x86"));
True(!VersionRules.Allows(Json("""[{"action":"allow","os":{"arch":"x86"}}]"""), arch: "x86_64"));
True(VersionRules.Allows(Json("""[{"action":"allow","os":{"name":"windows","version":"^10\\."}}]"""), osVersion: windows10));
True(!VersionRules.Allows(Json("""[{"action":"allow","os":{"name":"windows","version":"^10\\."}}]"""), osVersion: windows7));
True(!VersionRules.Allows(Json("""[{"action":"allow","features":{"is_demo_user":true}}]""")));
Same(VersionRules.MavenPath("org.ow2.asm:asm:9.6"), "org/ow2/asm/asm/9.6/asm-9.6.jar");
Same(VersionRules.MavenPath("a.b:c:1:client@lzma"), "a/b/c/1/c-1-client.lzma");
Throws<InvalidDataException>(() => VersionRules.MavenPath("broken"));
var merged = VersionRules.MergeLibraries([new() { Name = "org.ow2.asm:asm:9.6" }], [new() { Name = "org.ow2.asm:asm:9.3" }, new() { Name = "x:y:1" }]);
Same(string.Join(" ", merged.Select(l => l.Name)), "org.ow2.asm:asm:9.6 x:y:1");

// old Forge names
Same(ForgeInstaller.FullForgeVersion(["10.13.4.1614-1.7.10", "10.13.4.1558-1.7.10"], "10.13.4.1614"), "10.13.4.1614-1.7.10");
Same(ForgeInstaller.FullForgeVersion(["47.4.10", "47.4.1"], "47.4.1"), "47.4.1");
Same(ForgeInstaller.FullForgeVersion([], "47.4.1"), "47.4.1");

// splitting typed arguments
Same(string.Join("|", GameArguments.SplitArgs("""-Da=1 "-Dpath=C:\My Games" 'x y' "" z""")), """-Da=1|-Dpath=C:\My Games|x y||z""");
Same(GameArguments.SplitArgs("  ").Count, 0);

// the whole command line, with a swapped LWJGL
var home = Path.Combine(Path.GetTempPath(), $"orang tests {Guid.NewGuid():N}");
try
{
    var path = new MinecraftPath(home);
    var launcher = new MinecraftLauncher(path) { LwjglVersion = "3.3.6" };
    void Put(string file, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
    string Library(string name) => Path.Combine(path.Libraries, VersionRules.MavenPath(name).Replace('/', Path.DirectorySeparatorChar));
    foreach (var name in new[] { "org.lwjgl:lwjgl:3.3.3", "org.lwjgl:lwjgl:3.3.6", "com.example:lib:1" }) Put(Library(name));
    Put(path.GetVersionJarPath("1.21"));
    Put(path.GetVersionJsonPath("1.21"), """
        {"id":"1.21","type":"release","mainClass":"net.minecraft.client.main.Main",
        "libraries":[{"name":"org.lwjgl:lwjgl:3.3.3"},{"name":"com.example:lib:1"}],
        "arguments":{"game":["--username","${auth_player_name}","--gameDir","${game_directory}",{"rules":[{"action":"allow","features":{"is_demo_user":true}}],"value":"--demo"}],
        "jvm":["-Djava.library.path=${natives_directory}","-cp","${classpath}"]}}
        """);
    Put(Path.Combine(path.Libraries, "lwjgl-3.3.6.json"), """{"libraries":[{"name":"org.lwjgl:lwjgl:3.3.6","downloads":{"artifact":{"url":"https://a/lwjgl.jar","sha1":"","size":1}}}]}""");
    var game = Path.Combine(home, "my game");
    var process = await launcher.BuildProcessAsync("1.21", new MLaunchOption { Session = MSession.CreateOffline("Steve"), JavaPath = "javaw.exe", GameDirectory = game, Demo = true, MaximumRamMb = 2048 });
    var command = MinecraftLauncher.FormatCommandLine(process.StartInfo);
    True(command.StartsWith("javaw.exe -Xms"));
    True(command.Contains("-Xmx2048m"));
    True(command.Contains($"--gameDir \"{game}\""));
    True(command.Contains("--username Steve"));
    True(command.EndsWith("--demo"));
    True(command.Contains(Library("org.lwjgl:lwjgl:3.3.6")));
    True(!command.Contains(Library("org.lwjgl:lwjgl:3.3.3")));
    True(command.Contains(Library("com.example:lib:1")));
    True(command.Contains("natives-lwjgl-3.3.6"));

    // damaged downloads
    Put(Path.Combine(home, "file.bin"), "hello");
    var hash = BitConverter.ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes("hello"))).Replace("-", "");
    True(Downloader.IsValid(Path.Combine(home, "file.bin"), hash));
    True(!Downloader.IsValid(Path.Combine(home, "file.bin"), sha1));
    True(!Downloader.IsValid(Path.Combine(home, "missing.bin")));

    // a server that fails twice, then breaks off, then works
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    var requests = 0;
    var server = Task.Run(async () =>
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            await stream.ReadAsync(new byte[4096], 0, 4096);
            var answer = ++requests <= 2 ? "HTTP/1.1 503 Busy\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                : $"HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\n{(requests == 3 ? "he" : "hello")}";
            var bytes = Encoding.ASCII.GetBytes(answer);
            await stream.WriteAsync(bytes, 0, bytes.Length);
        }
    });
    var url = $"http://127.0.0.1:{((System.Net.IPEndPoint)listener.LocalEndpoint).Port}/file";
    var downloaded = Path.Combine(home, "download", "file.bin");
    await Downloader.GetAsync(url, downloaded, hash);
    Same(File.ReadAllText(downloaded), "hello");
    Same(requests, 4);
    var refused = false;
    try { await Downloader.GetAsync(url, Path.Combine(home, "download", "wrong.bin"), sha1); }
    catch (InvalidDataException) { refused = true; }
    True(refused);
    Same(Directory.GetFiles(Path.Combine(home, "download")).Length, 1);
    listener.Stop();

    // servers that stop answering in the middle
    var served = 0;
    async Task<(string Url, System.Net.Sockets.TcpListener Listener)> Serve(byte[] answer, bool hang)
    {
        await Task.Yield();
        var host = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        host.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var client = await host.AcceptTcpClientAsync();
                var stream = client.GetStream();
                await stream.ReadAsync(new byte[4096], 0, 4096);
                served++;
                await stream.WriteAsync(answer, 0, answer.Length);
                if (!hang) client.Dispose();
            }
        });
        return ($"127.0.0.1:{((System.Net.IPEndPoint)host.LocalEndpoint).Port}", host);
    }
    Downloader.StallLimit = TimeSpan.FromSeconds(1);
    foreach (var head in new[] { "Content-Length: 5\r\n\r\nhe", "Transfer-Encoding: chunked\r\n\r\n2\r\nhe\r\n" })
    {
        var (stuck, host) = await Serve(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n" + head), true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var error = "";
        try { await Downloader.GetAsync($"http://{stuck}/file", Path.Combine(home, "download", "stuck.bin")); }
        catch (Exception ex) { error = ex.GetType().Name; }
        Same(error, "TimeoutException");
        True(clock.Elapsed < TimeSpan.FromSeconds(30));
        using var stop = new CancellationTokenSource(300);
        try { await Downloader.GetAsync($"http://{stuck}/file", Path.Combine(home, "download", "stuck.bin"), ct: stop.Token); }
        catch (OperationCanceledException) { error = "stopped"; }
        Same(error, "stopped");
        Same(Directory.GetFiles(Path.Combine(home, "download")).Length, 1);
        host.Stop();
    }

    // launcher updates with a wrong hash never reach the installer
    typeof(UpdateManager).GetField("_isInstalled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, true);
    var updateSteps = new List<string>();
    UpdateManager.ProgressChanged += updateSteps.Add;
    var (site, siteHost) = await Serve(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\nhello"), false);
    var update = new UpdateInfo { UpdateAvailable = true, DownloadUrl = $"http://{site}/a.msi", AssetName = $"orang-test-{Guid.NewGuid():N}.msi", Sha256 = new string('a', 64), FileSize = 5 };
    True(!await UpdateManager.DownloadAndInstallUpdateAsync(update));
    True(updateSteps.Last().StartsWith("Download failed: Damaged download"));
    True(!File.Exists(Path.Combine(Path.GetTempPath(), update.AssetName)));

    // the same library listed twice
    served = 0;
    var twice = Path.Combine(home, "libraries", "twice.jar");
    await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Downloader.IfMissingAsync(twice, $"http://{site}/twice.jar", hash))));
    Same(File.ReadAllText(twice), "hello");
    Same(served, 1);
    siteHost.Stop();

    // server answers that are too big, too short or fine
    byte[] Status(int length, string body) => [0, 0, .. Enumerable.Range(0, 5).Select(i => (byte)((length >> (7 * i)) & 0x7F | (i < 4 ? 0x80 : 0))), .. Encoding.UTF8.GetBytes(body)];
    foreach (var (answer, online) in new[] { (Status(int.MaxValue, "{}"), -1), (Status((1 << 21) + 1, "{}"), -1), (Status(-1, "{}"), -1), (Status(1 << 21, "{}"), -1), (Status(24, """{"players":{"online":7}}"""), 7) })
    {
        var (address, host) = await Serve(answer, false);
        var before = GC.GetTotalMemory(true);
        Same((await ServerPinger.PingAsync(address))?.Online ?? -1, online);
        True(GC.GetTotalMemory(false) - before < 16 << 20);
        host.Stop();
    }

    // two installs at once keep their own files
    using (var first = new InstallerFiles("forge"))
    {
        using (var second = new InstallerFiles("forge"))
        {
            Put(first.Path("installer.jar"), "first");
            Put(second.Path("installer.jar"), "second");
        }
        Same(File.ReadAllText(first.Path("installer.jar")), "first");
    }

    // an own Java with the CVE gets the safety option
    foreach (var (version, option) in new[] { ("21.0.12", "-XX:-UseBASE64Intrinsics"), ("21.0.13.1", ""), ("22.0.2", "-XX:-UseBASE64Intrinsics"), ("1.8.0_402", "") })
    {
        Put(Path.Combine(home, "own", version, "release"), $"JAVA_VERSION=\"{version}\"");
        Same(string.Join(" ", JavaReleases.MitigationArgs(Path.Combine(home, "own", version, "bin", "javaw.exe"))), option);
    }

    // 32-bit Java gets 1024 MB at most, the folder name does not matter
    async Task<string> Command(string version, MLaunchOption launch, string folder = "")
        => MinecraftLauncher.FormatCommandLine((await new MinecraftLauncher(path) { LwjglFolder = folder }.BuildProcessAsync(version, launch)).StartInfo);
    string Exe(string folder, ushort machine)
    {
        var program = new byte[80];
        BitConverter.GetBytes((ushort)0x5A4D).CopyTo(program, 0);
        BitConverter.GetBytes(64).CopyTo(program, 60);
        BitConverter.GetBytes(0x4550).CopyTo(program, 64);
        BitConverter.GetBytes(machine).CopyTo(program, 68);
        var exe = Path.Combine(home, folder, "javaw.exe");
        Put(exe);
        File.WriteAllBytes(exe, program);
        return exe;
    }
    True((await Command("1.21", new() { JavaPath = Exe("jre 32", 0x014C), GameDirectory = game, MaximumRamMb = 4096 })).Contains("-Xmx1024m"));
    True((await Command("1.21", new() { JavaPath = Exe("jre 32", 0x014C), GameDirectory = game, MaximumRamMb = 768 })).Contains("-Xmx768m"));
    True((await Command("1.21", new() { JavaPath = Exe("jre-x86_64", 0x8664), GameDirectory = game, MaximumRamMb = 4096 })).Contains("-Xmx4096m"));

    // own LWJGL files, also for games with LWJGL 2
    var own = Path.Combine(home, "own lwjgl");
    foreach (var name in new[] { "lwjgl.jar", "glfw.dll", "OpenAL.dll" }) Put(Path.Combine(own, name));
    Put(Library("org.lwjgl.lwjgl:lwjgl:2.9.4"));
    Put(path.GetVersionJsonPath("1.8.9"), """{"id":"1.8.9","mainClass":"Main","minecraftArguments":"","libraries":[{"name":"org.lwjgl.lwjgl:lwjgl:2.9.4"},{"name":"com.example:lib:1"}]}""");
    foreach (var (version, stock) in new[] { ("1.21", "org.lwjgl:lwjgl:3.3.3"), ("1.8.9", "org.lwjgl.lwjgl:lwjgl:2.9.4") })
    {
        True((await Command(version, new() { JavaPath = "javaw.exe", GameDirectory = game })).Contains(Library(stock)));
        var changed = await Command(version, new() { JavaPath = "javaw.exe", GameDirectory = game }, own);
        True(changed.Contains(Path.Combine(own, "lwjgl.jar")));
        True(!changed.Contains(Library(stock)));
    }
    var native = new InstanceOptions { LwjglFolder = own, GlfwPath = Path.Combine(own, "glfw.dll"), OpenAlPath = Path.Combine(own, "OpenAL.dll") };
    Same(string.Join("|", GameArguments.LwjglArgs(native)), $"-Dorg.lwjgl.librarypath={own}|-Dorg.lwjgl.glfw.libname={native.GlfwPath}|-Dorg.lwjgl.openal.libname={native.OpenAlPath}");
    native.GlfwPath = native.OpenAlPath = native.LwjglFolder = Path.Combine(home, "missing");
    Same(GameArguments.LwjglArgs(native).Count(), 0);

    // a Java update that cannot be finished
    Put(Path.Combine(home, "java", "version"), "old");
    Throws<DirectoryNotFoundException>(() => JavaManager.SwapFolder(Path.Combine(home, "java.new"), Path.Combine(home, "java"), Path.Combine(home, "java.old")));
    Same(File.ReadAllText(Path.Combine(home, "java", "version")), "old");
    Put(Path.Combine(home, "java.new", "version"), "new");
    JavaManager.SwapFolder(Path.Combine(home, "java.new"), Path.Combine(home, "java"), Path.Combine(home, "java.old"));
    Same(File.ReadAllText(Path.Combine(home, "java", "version")), "new");

    // the list of mods that are on
    var mods = Path.Combine(home, "horizon");
    HorizonClient.SetModEnabled(mods, "map", true);
    HorizonClient.SetModEnabled(mods, "map2", false);
    HorizonClient.RemoveModState(mods, "map");
    Same(string.Join(",", HorizonClient.ReadModStates(mods).Select(s => $"{s.Key}={s.Value}")), "map2=False");
}
finally { try { Directory.Delete(home, true); } catch { } }

// file names from the internet
var root = Path.Combine(Path.GetTempPath(), "orang");
Same(Downloader.Inside(root, "a/b.jar"), Path.Combine(Path.GetFullPath(root), "a", "b.jar"));
Throws<InvalidDataException>(() => Downloader.Inside(root, "../b.jar"));
Throws<InvalidDataException>(() => Downloader.Inside(root, "../orang2/b.jar"));
Same(Downloader.FixUrl("http://maven.minecraftforge.net/a.jar"), "https://maven.minecraftforge.net/a.jar");
True(LwjglVersions.IsVersion("3.4.3-mojang"));
True(!LwjglVersions.IsVersion("../3.4.3"));

// which file an update takes
True(UpdateManager.IsInstaller("OrangLauncher-Windows-10.1.0.msi"));
True(!UpdateManager.IsInstaller("launcher_x86_win7_10.1.0.zip"));

// sign in pages
Same(MicrosoftAuthManager.QueryValue("https://login.live.com/oauth20_desktop.srf?code=M.C5+x%20y&lc=1", "code"), "M.C5 x y");
True(MicrosoftAuthManager.QueryValue("https://login.live.com/", "code") == null);
True(MicrosoftAuthManager.IsPageAfterLogin("https://account.microsoft.com/?lang=en"));
True(!MicrosoftAuthManager.IsPageAfterLogin("https://login.live.com/oauth20_authorize.srf"));

// CurseForge files
var file = CurseForgeClient.ParseFile(JsonNode.Parse("""{"id":5,"modId":7,"displayName":"Map 1.2","fileName":"map.jar","fileLength":9,"releaseType":2,"gameVersions":["1.21","Fabric","Client"],"hashes":[{"algo":2,"value":"m"},{"algo":1,"value":"s"}]}""")!);
Same(file.PrimaryFile!.Url, "https://www.curseforge.com/api/v1/mods/7/files/5/download");
Same(file.PrimaryFile.Hashes.Sha1, "s");
Same(string.Join(",", file.GameVersions), "1.21");
Same(string.Join(",", file.Loaders), "fabric");
Same(file.VersionType, "beta");

#if NET48
// folder links on Windows 7
byte[] Link(uint tag, int names, string target)
{
    var text = Encoding.Unicode.GetBytes(target);
    var data = new byte[names + text.Length];
    BitConverter.GetBytes(tag).CopyTo(data, 0);
    BitConverter.GetBytes((ushort)text.Length).CopyTo(data, 10);
    text.CopyTo(data, names);
    return data;
}
Same(FileLinks.ParseReparsePoint(Link(0xA0000003, 16, @"\??\C:\Games")), @"C:\Games");
Same(FileLinks.ParseReparsePoint(Link(0xA000000C, 20, @"..\shared")), @"..\shared");
True(FileLinks.ParseReparsePoint(Link(0x80000017, 16, "x")) == null);
#else
// signed Horizon releases
var keys = new Org.BouncyCastle.Crypto.Parameters.Ed25519PrivateKeyParameters(new byte[32]);
var publicKey = Convert.ToBase64String(keys.GeneratePublicKey().GetEncoded());
var sums = Encoding.UTF8.GetBytes("abc  horizon.zip\n");
var signer = new Org.BouncyCastle.Crypto.Signers.Ed25519Signer();
signer.Init(true, keys);
var message = Encoding.UTF8.GetBytes("horizon release v1\n").Concat(sums).ToArray();
signer.BlockUpdate(message, 0, message.Length);
var signature = signer.GenerateSignature();
True(HorizonClient.IsSignedRelease("v1", sums, signature, publicKey));
True(!HorizonClient.IsSignedRelease("v2", sums, signature, publicKey));
True(!HorizonClient.IsSignedRelease("v1", sums, signature));
#endif

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
