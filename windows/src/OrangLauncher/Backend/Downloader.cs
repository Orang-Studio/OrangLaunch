using System.Net;
using System.Security.Cryptography;
namespace OrangLauncher.Backend
{
    public static class Downloader
    {
        private const int Attempts = 4;
        public static TimeSpan StallLimit { get; set; } = TimeSpan.FromSeconds(60);
        private static readonly HttpClient Http = CreateClient();
        private static HttpClient CreateClient()
        {
            var client = new HttpClient(Managers.WebHandler.Create()) { Timeout = TimeSpan.FromMinutes(2) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "OrangLauncher");
            return client;
        }
        public static string FixUrl(string url)
        {
            foreach (var (old, current) in new[]
            {
                ("http://files.minecraftforge.net/maven/", "https://maven.minecraftforge.net/"),
                ("https://files.minecraftforge.net/maven/", "https://maven.minecraftforge.net/"),
                ("http://maven.minecraftforge.net/", "https://maven.minecraftforge.net/"),
                ("http://maven.fabricmc.net/", "https://maven.fabricmc.net/"),
                ("http://libraries.minecraft.net/", "https://libraries.minecraft.net/"),
                ("http://repo1.maven.org/", "https://repo1.maven.org/"),
            })
                if (url.StartsWith(old, StringComparison.OrdinalIgnoreCase))
                    return current + url[old.Length..];
            return url;
        }
        public static string Inside(string root, string relative)
        {
            var fullRoot = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Path is outside its folder: {relative}");
            return full;
        }
        // the hash length picks the algorithm
        public static string HashFile(string path, int hexLength)
        {
            using HashAlgorithm algorithm = hexLength switch
            {
                64 => SHA256.Create(),
                128 => SHA512.Create(),
                _ => SHA1.Create()
            };
            using var stream = File.OpenRead(path);
            return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        public static bool IsValid(string path, string? hash = null, long size = 0)
        {
            var info = new FileInfo(path);
            if (!info.Exists) return false;
            if (!string.IsNullOrEmpty(hash))
                return HashFile(path, hash.Length).Equals(hash, StringComparison.OrdinalIgnoreCase);
            return size > 0 ? info.Length == size : info.Length > 0;
        }
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> Busy = new(StringComparer.OrdinalIgnoreCase);
        // Forge lists some libraries twice and windows cant replace a file that is being read
        public static async Task IfMissingAsync(string dest, string url, string? hash = null, long size = 0, CancellationToken ct = default)
        {
            var gate = Busy.GetOrAdd(Path.GetFullPath(dest), _ => new SemaphoreSlim(1));
            await gate.WaitAsync(ct);
            try
            {
                if (!IsValid(dest, hash, size)) await GetAsync(url, dest, hash, size, null, ct);
            }
            finally { gate.Release(); }
        }
        public static async Task GetAsync(string url, string dest, string? hash = null, long size = 0, Action<long, long>? progress = null, CancellationToken ct = default)
        {
            url = FixUrl(url);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            var part = $"{dest}.{Guid.NewGuid():N}.part";
            try
            {
                for (int attempt = 1; ; attempt++)
                {
                    try
                    {
                        await FetchAsync(url, part, progress, ct);
                        if (!IsValid(part, hash, size))
                            throw new InvalidDataException($"Damaged download: {url}");
                        File.Move(part, dest, true);
                        return;
                    }
                    catch (Exception ex) when (attempt < Attempts && !ct.IsCancellationRequested && CanRetry(ex))
                    {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)), ct);
                    }
                    catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
                    {
                        throw new TimeoutException($"The download stopped: {url}", ex);
                    }
                }
            }
            finally
            {
                try { File.Delete(part); } catch { }
            }
        }
        private static bool CanRetry(Exception ex)
        {
            if (ex is MissingFileException) return false;
            return ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException;
        }
        private static async Task FetchAsync(string url, string part, Action<long, long>? progress, CancellationToken ct)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(StallLimit);
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden)
                throw new MissingFileException($"{(int)response.StatusCode} for {url}");
            response.EnsureSuccessStatusCode();
            // .NET Framework streams ignore the token, closing the response stops them
            using var closer = stall.Token.Register(response.Dispose);
            var total = response.Content.Headers.ContentLength ?? -1;
            using var source = await response.Content.ReadAsStreamAsync();
            using var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            try
            {
                while ((read = await source.ReadAsync(buffer, 0, buffer.Length, stall.Token)) > 0)
                {
                    stall.CancelAfter(StallLimit);
                    await target.WriteAsync(buffer, 0, read, ct);
                    done += read;
                    progress?.Invoke(done, total);
                }
            }
            catch (Exception ex) when (stall.IsCancellationRequested)
            {
                throw new OperationCanceledException(ex.Message, ex, stall.Token);
            }
            stall.Token.ThrowIfCancellationRequested();
            if (total >= 0 && done != total)
                throw new InvalidDataException($"Incomplete download: {url}");
        }
    }
    public class MissingFileException(string message) : HttpRequestException(message);
}
