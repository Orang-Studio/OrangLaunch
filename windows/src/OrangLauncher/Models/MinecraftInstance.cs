namespace OrangLauncher.Models
{
    public class InstanceOptions
    {
        public string JvmArgs { get; set; } = "";
        public int ResWidth { get; set; }
        public int ResHeight { get; set; }
        public bool Fullscreen { get; set; }
        public bool FullscreenManaged { get; set; }
        public bool ResManaged { get; set; }
        public int MinRamMb { get; set; }
        public int PermGenMb { get; set; }
        public string PreLaunchCmd { get; set; } = "";
        public string WrapperCmd { get; set; } = "";
        public string PostExitCmd { get; set; } = "";
        public bool LegacyFixes { get; set; }
        public bool AntiBan { get; set; } = true;
        public bool Demo { get; set; }
        public bool DiscreteGpu { get; set; }
        public string LwjglVersion { get; set; } = "";
        public string LwjglFolder { get; set; } = "";
        public string GlfwPath { get; set; } = "";
        public string OpenAlPath { get; set; } = "";
        public string HorizonClientPath { get; set; } = "";
        public string HorizonPreparePath { get; set; } = "";
        public string HorizonQuickWorld { get; set; } = "";
        public bool HorizonDevSp { get; set; }
        public InstanceOptions Clone() => (InstanceOptions)MemberwiseClone();
    }
    public class MinecraftInstance
    {
        public string InstanceId { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "New Instance";
        public string Version { get; set; } = "1.20.1";
        public string ModLoader { get; set; } = "vanilla";
        public string LoaderVersion { get; set; } = "";
        public string Ram { get; set; } = "4096";
        public string JavaArgs { get; set; } = "";
        public string? JavaPath { get; set; }
        public string? Icon { get; set; }
        public string PerformanceTier { get; set; } = "Auto";
        public DateTime Created { get; set; } = DateTime.Now;
        public DateTime LastPlayed { get; set; }
        public long PlayTimeSeconds { get; set; }
        public string? InstalledVersionName { get; set; }
        public string EnvVars { get; set; } = "";
        public InstanceOptions Options { get; set; } = new();
        public string BasePath => Path.Combine(Managers.PlatformPaths.GetInstancesDir(), InstanceId);
        public string MinecraftDir => Path.Combine(BasePath, ".minecraft");
        public string ModsDir => Path.Combine(MinecraftDir, IsHorizon ? "horizon-mods" : "mods");
        public string NativeModsDir => Path.Combine(MinecraftDir, Managers.HorizonClient.NativeModsFolder);
        public string SavesDir => Path.Combine(MinecraftDir, "saves");
        public string ResourcePacksDir => Path.Combine(MinecraftDir, "resourcepacks");
        public string ShaderPacksDir => Path.Combine(MinecraftDir, "shaderpacks");
        public string ScreenshotsDir => Path.Combine(MinecraftDir, "screenshots");
        public string LoaderKey => string.IsNullOrWhiteSpace(ModLoader) || ModLoader.Equals("none", StringComparison.OrdinalIgnoreCase)
            ? "vanilla" : ModLoader.Trim().ToLowerInvariant();
        public bool IsVanilla => LoaderKey == "vanilla";
        public bool IsHorizon => LoaderKey == "horizon";
        [System.Text.Json.Serialization.JsonIgnore]
        public string Summary
        {
            get
            {
                static int Count(string dir, Func<string, bool> wanted) => Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir).Count(wanted) : 0;
                var parts = new List<string>();
                try
                {
                    var mods = Count(ModsDir, f => f.EndsWith(IsHorizon ? ".hmod" : ".jar", StringComparison.OrdinalIgnoreCase)) + (IsHorizon ? Count(NativeModsDir, f => f.EndsWith(".hmod", StringComparison.OrdinalIgnoreCase)) : 0);
                    parts.Add(Managers.LocalizationManager.T("QT_MODS_COUNT", "{n} mods", ("n", mods)));
                    parts.Add(Managers.LocalizationManager.T("QT_WORLDS_COUNT", "{n} worlds", ("n", Count(SavesDir, Directory.Exists))));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                if (PlayTimeSeconds > 0)
                    parts.Add(Managers.LocalizationManager.T("QT_PLAYED", "{h}h {m}m played", ("h", PlayTimeSeconds / 3600), ("m", PlayTimeSeconds % 3600 / 60)));
                return string.Join(", ", parts);
            }
        }
        public int RamMb
        {
            get
            {
                var digits = new string((Ram ?? "").Where(char.IsDigit).ToArray());
                if (!int.TryParse(digits, out var val) || val <= 0) return 4096;
                var upper = (Ram ?? "").ToUpperInvariant();
                if (upper.Contains('G') || val < 64) return val * 1024;
                return val;
            }
            set => Ram = Math.Max(256, value).ToString();
        }
    }
}