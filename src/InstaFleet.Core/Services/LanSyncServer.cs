using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace InstaFleet.Core.Services;

/// <summary>
/// Lightweight non-admin HTTP/1.1 LAN Sync Server over TcpListener.
/// Exchanges AES-256-GCM encrypted SyncBundles with the Android InstaFleet app over Wi-Fi.
/// </summary>
public sealed class LanSyncServer : IDisposable
{
    private const int MaxBodyBytes = 16 * 1024 * 1024;
    private readonly Func<string> _syncCodeProvider;
    private readonly Func<string, Task<string>> _handleEncryptedSyncAsync;
    private readonly Action<string>? _onLog;

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public bool IsRunning => _listener is not null;
    public int Port { get; private set; }

    public LanSyncServer(
        Func<string> syncCodeProvider,
        Func<string, Task<string>> handleEncryptedSyncAsync,
        Action<string>? onLog = null)
    {
        _syncCodeProvider = syncCodeProvider;
        _handleEncryptedSyncAsync = handleEncryptedSyncAsync;
        _onLog = onLog;
    }

    public void Start(int port)
    {
        if (IsRunning) Stop();
        Port = Math.Clamp(port, 1024, 65535);
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, Port);
        _listener.Start();
        _onLog?.Invoke($"LAN Sync Server listening on port {Port}.");
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_listener, _cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _onLog?.Invoke("LAN Sync Server stopped.");
    }

    public static List<string> GetLocalLanUrls(int port)
    {
        var urls = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                    {
                        var url = $"http://{ua.Address}:{port}";
                        if (!urls.Contains(url)) urls.Add(url);
                    }
                }
            }
        }
        catch { }
        if (urls.Count == 0) urls.Add($"http://127.0.0.1:{port}");
        return urls;
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { if (ct.IsCancellationRequested) break; }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            client.ReceiveTimeout = 20_000;
            client.SendTimeout = 20_000;
            try
            {
                using var stream = client.GetStream();
                var req = await ReadHttpRequestAsync(stream, ct).ConfigureAwait(false);
                if (req is null) return;

                if (req.Method == "GET" && req.Path == "/api/ping")
                {
                    await WriteResponseAsync(stream, 200, "OK", "application/json",
                        """{"app":"InstaFleet","version":"2.0.0","sync":"encrypted-v1"}""").ConfigureAwait(false);
                    return;
                }

                if (req.Method == "POST" && req.Path == "/api/sync")
                {
                    var syncCode = _syncCodeProvider();
                    if (string.IsNullOrWhiteSpace(syncCode) || syncCode.Length < 6)
                    {
                        await WriteResponseAsync(stream, 503, "Service Unavailable", "application/json",
                            """{"error":"Sync code not configured on Windows host."}""").ConfigureAwait(false);
                        return;
                    }

                    req.Headers.TryGetValue("x-instafleet-timestamp", out var tsStr);
                    req.Headers.TryGetValue("x-instafleet-auth", out var authHex);
                    if (!long.TryParse(tsStr, out var tsSec) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - tsSec) > 300)
                    {
                        await WriteResponseAsync(stream, 401, "Unauthorized", "application/json",
                            """{"error":"Missing or stale sync timestamp (check phone/PC clock)."}""").ConfigureAwait(false);
                        return;
                    }

                    var expected = SyncCrypto.ComputeHmacHex(syncCode, tsStr!, req.Body);
                    if (!SyncCrypto.FixedTimeEqualsHex(expected, authHex ?? string.Empty))
                    {
                        _onLog?.Invoke($"Rejected unauthorized sync attempt from {client.Client.RemoteEndPoint}.");
                        await WriteResponseAsync(stream, 401, "Unauthorized", "application/json",
                            """{"error":"Invalid sync code."}""").ConfigureAwait(false);
                        return;
                    }

                    var envelopeIn = Encoding.UTF8.GetString(req.Body);
                    var envelopeOut = await _handleEncryptedSyncAsync(envelopeIn).ConfigureAwait(false);
                    _onLog?.Invoke($"Completed encrypted two-way sync with {client.Client.RemoteEndPoint}.");
                    await WriteResponseAsync(stream, 200, "OK", "application/json", envelopeOut).ConfigureAwait(false);
                    return;
                }

                await WriteResponseAsync(stream, 404, "Not Found", "application/json", """{"error":"Unknown endpoint"}""").ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex)
            {
                try { await WriteResponseAsync(client.GetStream(), 401, "Unauthorized", "application/json", $"{{\"error\":\"{EscapeJson(ex.Message)}\"}}").ConfigureAwait(false); } catch { }
            }
            catch (Exception ex)
            {
                _onLog?.Invoke($"Sync request error: {ex.Message}");
                try { await WriteResponseAsync(client.GetStream(), 500, "Internal Server Error", "application/json", $"{{\"error\":\"{EscapeJson(ex.Message)}\"}}").ConfigureAwait(false); } catch { }
            }
        }
    }

    private sealed record HttpReq(string Method, string Path, Dictionary<string, string> Headers, byte[] Body);

    private static async Task<HttpReq?> ReadHttpRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var headerBuf = new MemoryStream();
        var one = new byte[1];
        var matched = 0;
        while (headerBuf.Length < 32 * 1024)
        {
            var r = await stream.ReadAsync(one.AsMemory(0, 1), ct).ConfigureAwait(false);
            if (r == 0) return null;
            var b = one[0];
            headerBuf.WriteByte(b);
            if ((matched is 0 or 2 && b == '\r') || (matched is 1 or 3 && b == '\n'))
            {
                matched++;
                if (matched == 4) break;
            }
            else
            {
                matched = b == '\r' ? 1 : 0;
            }
        }

        var headerText = Encoding.ASCII.GetString(headerBuf.ToArray());
        var lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;
        var parts = lines[0].Split(' ');
        if (parts.Length < 2) return null;
        var method = parts[0].ToUpperInvariant();
        var path = parts[1].Split('?')[0];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var idx = lines[i].IndexOf(':');
            if (idx <= 0) continue;
            headers[lines[i][..idx].Trim()] = lines[i][(idx + 1)..].Trim();
        }

        var contentLength = 0;
        if (headers.TryGetValue("content-length", out var clStr))
            int.TryParse(clStr, out contentLength);
        if (contentLength < 0 || contentLength > MaxBodyBytes)
            throw new InvalidDataException("Sync payload exceeds 16 MB limit.");

        var body = new byte[contentLength];
        var offset = 0;
        while (offset < contentLength)
        {
            var read = await stream.ReadAsync(body.AsMemory(offset, contentLength - offset), ct).ConfigureAwait(false);
            if (read == 0) break;
            offset += read;
        }
        return new HttpReq(method, path, headers, body);
    }

    private static async Task WriteResponseAsync(NetworkStream stream, int code, string reason, string contentType, string body)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var header = $"HTTP/1.1 {code} {reason}\r\n" +
                     $"Content-Type: {contentType}; charset=utf-8\r\n" +
                     $"Content-Length: {bodyBytes.Length}\r\n" +
                     $"Connection: close\r\n\r\n";
        var headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes).ConfigureAwait(false);
        await stream.WriteAsync(bodyBytes).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    private static string EscapeJson(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");

    public void Dispose() => Stop();
}
