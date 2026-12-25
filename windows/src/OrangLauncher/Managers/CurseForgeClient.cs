using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OrangLauncher.Backend;
namespace OrangLauncher.Managers
{
    public static class CurseForgeClient
    {
        private const string PublicApi = "https://api.curse.tools/v1";
        private const string OfficialApi = "https://api.curseforge.com/v1";
        private const int FilePageSize = 50;
        private static readonly string ApiKey = Environment.GetEnvironmentVariable("CURSEFORGE_API_KEY")?.Trim() ?? "";
        private static readonly HttpClient Http = CreateClient();
        // Windows 7 shares no cipher with the CurseForge file servers
        public static bool CanDownload => !WindowsInfo.IsBefore10;
        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "OrangLauncher");
            if (ApiKey.Length > 0) client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", ApiKey);
            return client;
        }
        private static int ClassId(string type) => type switch
        {
            "modpack" => 4471,
            "resourcepack" => 12,
            "shader" => 6552,
            "datapack" => 6945,
            _ => 6
        };
        private static int LoaderId(string? loader) => loader?.ToLowerInvariant() switch
        {
            "forge" => 1,
            "fabric" => 4,
            "quilt" => 5,
            "neoforge" => 6,
            _ => 0
        };
        private static int SortField(string sort) => sort switch
        {
            "downloads" => 6,
            "newest" => 11,
            "updated" => 3,
            _ => 2
        };
        public static string PageUrl(string type, string slug)
        {
            var section = type switch
            {
                "modpack" => "modpacks",
                "resourcepack" => "texture-packs",
                "shader" => "shaders",
                "datapack" => "data-packs",
                _ => "mc-mods"
            };
            return $"https://www.curseforge.com/minecraft/{section}/{slug}";
        }
        private static async Task<JsonNode?> SendAsync(string path, object? body = null)
        {
            var url = (ApiKey.Length > 0 ? OfficialApi : PublicApi) + path;
            using var content = body == null ? null : new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = content == null ? await Http.GetAsync(url) : await Http.PostAsync(url, content);
            response.EnsureSuccessStatusCode();
            return JsonNode.Parse(await response.Content.ReadAsStringAsync());
        }
        private static string Text(JsonNode? node) => node?.ToString() ?? "";
        private static long Number(JsonNode? node) => long.TryParse(Text(node), out var n) ? n : 0;
        private static IEnumerable<JsonNode> Items(JsonNode? node) => (node as JsonArray)?.OfType<JsonNode>() ?? Enumerable.Empty<JsonNode>();
        public static async Task<ModrinthSearchResult> SearchAsync(string query, string type, string? mcVersion, string? loader, string sort, int offset, int limit, string? category)
        {
            var url = $"/mods/search?gameId=432&classId={ClassId(type)}&sortField={SortField(sort)}&sortOrder=desc&index={offset}&pageSize={limit}";
            if (!string.IsNullOrWhiteSpace(query)) url += "&searchFilter=" + Uri.EscapeDataString(query.Trim());
            if (!string.IsNullOrEmpty(mcVersion)) url += "&gameVersion=" + Uri.EscapeDataString(mcVersion);
            if (LoaderId(loader) > 0) url += $"&modLoaderType={LoaderId(loader)}";
            if (int.TryParse(category, out var categoryId)) url += $"&categoryId={categoryId}";
            var root = await SendAsync(url);
            return new ModrinthSearchResult
            {
                Hits = Items(root?["data"]).Select(ParseProject).ToList(),
                // the api refuses offsets above this
                TotalHits = Math.Min(Number(root?["pagination"]?["totalCount"]), 10000)
            };
        }
        public static async Task<ModrinthProject?> GetProjectAsync(string id)
        {
            var data = (await SendAsync($"/mods/{id}"))?["data"];
            return data == null ? null : ParseProject(data);
        }
        public static async Task<string> GetDescriptionAsync(string id) => Text((await SendAsync($"/mods/{id}/description"))?["data"]);
        public static async Task<string> GetChangelogAsync(string id, string fileId) => Text((await SendAsync($"/mods/{id}/files/{fileId}/changelog"))?["data"]);
        public static async Task<List<(string Id, string Name)>> GetCategoriesAsync(string type)
            => Items((await SendAsync($"/categories?gameId=432&classId={ClassId(type)}"))?["data"])
                .Select(c => (Id: Text(c["id"]), Name: Text(c["name"])))
                .Where(c => c.Name.Length > 0)
                .GroupBy(c => c.Name).Select(g => g.First())
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        public static async Task<List<ModrinthVersion>> GetFilesAsync(string id, string? mcVersion = null, string? loader = null)
        {
            var url = $"/mods/{id}/files?pageSize={FilePageSize}";
            if (!string.IsNullOrEmpty(mcVersion)) url += "&gameVersion=" + Uri.EscapeDataString(mcVersion);
            if (LoaderId(loader) > 0) url += $"&modLoaderType={LoaderId(loader)}";
            var found = new List<ModrinthVersion>();
            for (int page = 0; page < 20; page++)
            {
                var root = await SendAsync($"{url}&index={page * FilePageSize}");
                found.AddRange(Items(root?["data"]).Select(ParseFile));
                if ((page + 1) * FilePageSize >= Number(root?["pagination"]?["totalCount"])) break;
            }
            return found.Where(f => ModrinthClient.IsCompatible(f, mcVersion, loader)).OrderByDescending(f => f.DatePublished).ToList();
        }
        public static async Task<List<ModrinthVersion>> GetFilesByIdAsync(IEnumerable<long> fileIds)
            => Items((await SendAsync("/mods/files", new { fileIds = fileIds.ToArray() }))?["data"]).Select(ParseFile).ToList();
        public static async Task<string?> InstallAsync(string id, string destDir, string? mcVersion = null, string? loader = null)
        {
            var file = ModrinthClient.PickBestVersion(await GetFilesAsync(id, mcVersion, loader))?.PrimaryFile;
            return file == null ? null : await ModrinthClient.DownloadAsync(file, destDir);
        }
        public static ModrinthProject ParseProject(JsonNode mod) => new()
        {
            ProjectId = Text(mod["id"]),
            Slug = Text(mod["slug"]),
            Title = Text(mod["name"]),
            Description = Text(mod["summary"]),
            IconUrl = Text(mod["logo"]?["thumbnailUrl"]),
            Author = string.Join(", ", Items(mod["authors"]).Select(a => Text(a["name"]))),
            Downloads = Number(mod["downloadCount"]),
            Categories = Items(mod["categories"]).Select(c => Text(c["name"])).ToList()
        };
        public static ModrinthVersion ParseFile(JsonNode file)
        {
            var tags = Items(file["gameVersions"]).Select(Text).ToList();
            var projectId = Text(file["modId"]);
            var url = Text(file["downloadUrl"]);
            if (url.Length == 0) url = $"https://www.curseforge.com/api/v1/mods/{projectId}/files/{Text(file["id"])}/download";
            return new ModrinthVersion
            {
                Id = Text(file["id"]),
                ProjectId = projectId,
                Name = Text(file["displayName"]),
                VersionNumber = Text(file["displayName"]),
                GameVersions = tags.Where(t => t.Length > 0 && char.IsDigit(t[0])).ToList(),
                Loaders = tags.Select(t => t.ToLowerInvariant()).Where(t => LoaderId(t) > 0).ToList(),
                VersionType = Number(file["releaseType"]) switch { 2 => "beta", 3 => "alpha", _ => "release" },
                DatePublished = DateTime.TryParse(Text(file["fileDate"]), out var date) ? date : default,
                Files =
                {
                    new ModrinthVersionFile
                    {
                        Primary = true,
                        Url = url,
                        Filename = Text(file["fileName"]),
                        Size = Number(file["fileLength"]),
                        Hashes = { Sha1 = Items(file["hashes"]).Where(h => Number(h["algo"]) == 1).Select(h => Text(h["value"])).FirstOrDefault() }
                    }
                }
            };
        }
    }
}
