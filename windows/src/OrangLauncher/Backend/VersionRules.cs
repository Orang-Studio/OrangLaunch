using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace OrangLauncher.Backend
{
    public static class VersionRules
    {
        public static string Arch { get; } = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X86 => "x86",
            Architecture.Arm64 => "arm64",
            _ => "x86_64"
        };
        // the last matching rule decides, like in the official launcher
        public static bool Allows(JsonElement rules, Dictionary<string, bool>? features = null, string? arch = null, Version? osVersion = null)
        {
            bool allowed = false;
            foreach (var rule in rules.EnumerateArray())
                if (Matches(rule, features, arch ?? Arch, osVersion ?? Managers.WindowsInfo.Version))
                    allowed = rule.TryGetProperty("action", out var action) && action.GetString() == "allow";
            return allowed;
        }
        private static bool Matches(JsonElement rule, Dictionary<string, bool>? features, string arch, Version osVersion)
        {
            if (rule.TryGetProperty("os", out var os))
            {
                if (os.TryGetProperty("name", out var name) && name.GetString() != "windows") return false;
                if (os.TryGetProperty("arch", out var wanted) && !SameArch(wanted.GetString(), arch)) return false;
                if (os.TryGetProperty("version", out var pattern) && !Regex.IsMatch(osVersion.ToString(), pattern.GetString() ?? "")) return false;
                if (os.TryGetProperty("versionRange", out var range))
                {
                    if (range.TryGetProperty("min", out var min) && Version.TryParse(min.GetString(), out var low) && osVersion < low) return false;
                    if (range.TryGetProperty("max", out var max) && Version.TryParse(max.GetString(), out var high) && osVersion >= high) return false;
                }
            }
            if (rule.TryGetProperty("features", out var wantedFeatures))
                foreach (var feature in wantedFeatures.EnumerateObject())
                {
                    var active = features != null && features.TryGetValue(feature.Name, out var on) && on;
                    if (active != (feature.Value.ValueKind == JsonValueKind.True)) return false;
                }
            return true;
        }
        private static bool SameArch(string? wanted, string arch) => wanted switch
        {
            "x86" or "i386" => arch == "x86",
            "x64" or "x86_64" or "amd64" => arch == "x86_64",
            "arm64" or "aarch64" => arch == "arm64",
            _ => wanted == arch
        };
        public static List<string> Values(JsonElement argument)
        {
            var result = new List<string>();
            if (argument.ValueKind == JsonValueKind.String)
                result.Add(argument.GetString()!);
            else if (argument.ValueKind == JsonValueKind.Object && argument.TryGetProperty("value", out var value))
            {
                if (value.ValueKind == JsonValueKind.String) result.Add(value.GetString()!);
                else if (value.ValueKind == JsonValueKind.Array)
                    result.AddRange(value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!));
            }
            return result;
        }
        public static IEnumerable<string> Expand(IEnumerable<object>? arguments, Dictionary<string, bool>? features = null)
        {
            foreach (var item in arguments ?? [])
            {
                if (item is not JsonElement argument) continue;
                if (argument.ValueKind == JsonValueKind.Object && argument.TryGetProperty("rules", out var rules) && !Allows(rules, features)) continue;
                foreach (var value in Values(argument)) yield return value;
            }
        }
        // group:artifact:version[:classifier][@extension]
        public static string MavenPath(string name)
        {
            var extension = "jar";
            var at = name.IndexOf('@');
            if (at >= 0)
            {
                extension = name[(at + 1)..];
                name = name[..at];
            }
            var parts = name.Split(':');
            if (parts.Length < 3) throw new InvalidDataException($"Bad library name: {name}");
            var classifier = parts.Length > 3 ? $"-{parts[3]}" : "";
            return $"{parts[0].Replace('.', '/')}/{parts[1]}/{parts[2]}/{parts[1]}-{parts[2]}{classifier}.{extension}";
        }
        public static string LibraryKey(VersionLibrary lib)
        {
            var parts = lib.Name.Split('@')[0].Split(':');
            var key = parts.Length < 3 ? lib.Name : $"{parts[0]}:{parts[1]}:{(parts.Length > 3 ? parts[3] : "")}";
            // old versions list a jar and its natives as two entries with one name
            return lib.Natives is { Count: > 0 } ? key + ":natives" : key;
        }
        public static List<VersionLibrary> MergeLibraries(List<VersionLibrary>? child, List<VersionLibrary>? parent)
        {
            var merged = new List<VersionLibrary>(child ?? []);
            var taken = new HashSet<string>(merged.Select(LibraryKey));
            merged.AddRange((parent ?? []).Where(lib => !taken.Contains(LibraryKey(lib))));
            return merged;
        }
    }
}
