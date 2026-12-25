#if NETFRAMEWORK
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;
#endif
namespace OrangLauncher.Managers
{
    public static class WebHandler
    {
        public static bool NeedsOwnTls(Uri uri) => uri.Scheme == "https"
            && new[] { "cdn.modrinth.com", "forgecdn.net", "curseforge.com", "curse.tools" }.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
#if !NETFRAMEWORK
        public static HttpMessageHandler Create() => new HttpClientHandler();
#else
        public static HttpMessageHandler Create() => WindowsInfo.IsBefore10 ? new OwnTlsHandler() : new HttpClientHandler();
        // Windows 7 to 8.1 share no cipher with the CurseForge servers and Modrinth files, so those get an own TLS
        public sealed class OwnTlsHandler : HttpClientHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                for (int hop = 0; hop < 8 && NeedsOwnTls(request.RequestUri); hop++)
                {
                    var body = request.Content == null ? null : await request.Content.ReadAsByteArrayAsync();
                    var response = await Task.Run(() => Fetch(request, body, ct), ct);
                    if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } next) return response;
                    response.Dispose();
                    next = new Uri(request.RequestUri, next);
                    if (next.Scheme != "https") throw new HttpRequestException($"Unsafe redirect to {next}");
                    var follow = new HttpRequestMessage(HttpMethod.Get, next);
                    foreach (var h in request.Headers.Where(h => h.Key != "x-api-key" || next.Host == request.RequestUri.Host)) follow.Headers.TryAddWithoutValidation(h.Key, h.Value);
                    request = follow;
                }
                return await base.SendAsync(request, ct);
            }
            private static HttpResponseMessage Fetch(HttpRequestMessage request, byte[]? body, CancellationToken ct)
            {
                var uri = request.RequestUri;
                var tcp = new TcpClient { ReceiveTimeout = 60000, SendTimeout = 60000 };
                try
                {
                    using var stop = ct.Register(tcp.Close);
                    var proxy = WebRequest.DefaultWebProxy;
                    var via = proxy == null || proxy.IsBypassed(uri) ? uri : proxy.GetProxy(uri) ?? uri;
                    tcp.Connect(via.Host, via.Port);
                    var plain = tcp.GetStream();
                    if (via != uri) Tunnel(plain, uri, proxy!.Credentials?.GetCredential(via, "Basic"));
                    var tls = new TlsClientProtocol(plain);
                    tls.Connect(new Client(uri.Host));
                    var stream = tls.Stream;
                    // 1.0 answers are never sent in chunks
                    var head = new StringBuilder($"{request.Method} {uri.PathAndQuery} HTTP/1.0\r\nHost: {uri.Host}\r\nConnection: close\r\n");
                    foreach (var h in request.Headers) head.Append($"{h.Key}: {string.Join(h.Key == "User-Agent" ? " " : ", ", h.Value)}\r\n");
                    if (body != null) head.Append($"Content-Type: {request.Content.Headers.ContentType}\r\nContent-Length: {body.Length}\r\n");
                    var bytes = Encoding.ASCII.GetBytes(head.Append("\r\n").ToString());
                    stream.Write(bytes, 0, bytes.Length);
                    if (body != null) stream.Write(body, 0, body.Length);
                    stream.Flush();
                    var response = new HttpResponseMessage(ReadStatus(stream)) { RequestMessage = request, Content = new StreamContent(new Owned(stream, tcp)) };
                    while (ReadLine(stream) is { Length: > 0 } line)
                    {
                        var parts = line.Split([':'], 2);
                        if (parts.Length == 2 && !response.Headers.TryAddWithoutValidation(parts[0], parts[1].Trim())) response.Content.Headers.TryAddWithoutValidation(parts[0], parts[1].Trim());
                    }
                    return response;
                }
                catch (Exception ex)
                {
                    tcp.Close();
                    ct.ThrowIfCancellationRequested();
                    throw new HttpRequestException($"{uri.Host}: {ex.Message}", ex);
                }
            }
            private static void Tunnel(Stream stream, Uri uri, NetworkCredential? login)
            {
                var auth = login == null || login.UserName.Length == 0 ? "" : $"Proxy-Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login.UserName}:{login.Password}"))}\r\n";
                var bytes = Encoding.ASCII.GetBytes($"CONNECT {uri.Host}:{uri.Port} HTTP/1.1\r\nHost: {uri.Host}:{uri.Port}\r\n{auth}\r\n");
                stream.Write(bytes, 0, bytes.Length);
                var status = ReadStatus(stream);
                while (ReadLine(stream).Length > 0) { }
                if (status != HttpStatusCode.OK) throw new IOException($"The proxy answered {(int)status}");
            }
            private static HttpStatusCode ReadStatus(Stream stream)
                => ReadLine(stream).Split(' ') is [var http, var code, ..] && http.StartsWith("HTTP/") && int.TryParse(code, out var n) ? (HttpStatusCode)n : throw new IOException("Not a web answer");
            private static string ReadLine(Stream stream)
            {
                var line = new StringBuilder();
                while (stream.ReadByte() is var b && b != '\n')
                {
                    if (b < 0 || line.Length > 16384) throw new IOException("The answer stopped too early");
                    if (b != '\r') line.Append((char)b);
                }
                return line.ToString();
            }
        }
        private sealed class Owned(Stream inner, TcpClient tcp) : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            // closing the socket also wakes a read that waits
            protected override void Dispose(bool disposing) { tcp.Close(); base.Dispose(disposing); }
        }
        private sealed class Client(string host) : DefaultTlsClient(new BcTlsCrypto(new SecureRandom()))
        {
            protected override IList<ServerName> GetSniServerNames() => [new ServerName(NameType.host_name, Encoding.ASCII.GetBytes(host))];
            public override TlsAuthentication GetAuthentication() => new Check(host);
        }
        private sealed class Check(string host) : TlsAuthentication
        {
            public TlsCredentials? GetClientCredentials(Org.BouncyCastle.Tls.CertificateRequest request) => null;
            public void NotifyServerCertificate(TlsServerCertificate server)
            {
                var certs = server.Certificate.GetCertificateList().Select(c => new X509Certificate2(c.GetEncoded())).ToArray();
                if (!IsTrusted(certs, host)) throw new TlsFatalAlert(AlertDescription.bad_certificate);
            }
        }
        // Windows itself judges the certificate, the same way it does for a browser
        public static bool IsTrusted(X509Certificate2[] certs, string host)
        {
            if (certs.Length == 0) return false;
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            foreach (var extra in certs.Skip(1)) chain.ChainPolicy.ExtraStore.Add(extra);
            if (!chain.Build(certs[0])) return false;
            var name = Marshal.StringToHGlobalUni(host);
            var https = new HttpsPolicy { Size = Marshal.SizeOf<HttpsPolicy>(), AuthType = 2, ServerName = name };
            var extraPara = Marshal.AllocHGlobal(https.Size);
            try
            {
                Marshal.StructureToPtr(https, extraPara, false);
                var para = new PolicyPara { Size = Marshal.SizeOf<PolicyPara>(), Extra = extraPara };
                var status = new PolicyStatus { Size = Marshal.SizeOf<PolicyStatus>() };
                return CertVerifyCertificateChainPolicy(new IntPtr(4), chain.ChainContext, ref para, ref status) && status.Error == 0;
            }
            finally
            {
                Marshal.FreeHGlobal(extraPara);
                Marshal.FreeHGlobal(name);
            }
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct HttpsPolicy { public int Size, AuthType, Checks; public IntPtr ServerName; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PolicyPara { public int Size, Flags; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PolicyStatus { public int Size, Error, ChainIndex, ElementIndex; public IntPtr Extra; }
        [DllImport("crypt32.dll")]
        private static extern bool CertVerifyCertificateChainPolicy(IntPtr policy, IntPtr chain, ref PolicyPara para, ref PolicyStatus status);
#endif
    }
}
