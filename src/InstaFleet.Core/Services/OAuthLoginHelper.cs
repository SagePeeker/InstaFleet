using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class ResolvedProfileInfo
{
    public string IgUserId { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public long FollowersCount { get; init; }
    public string AccessToken { get; init; } = string.Empty;
    public DateTimeOffset? TokenExpiresAt { get; init; }
    public AuthProvider AuthProvider { get; init; }
}

/// <summary>
/// Official Meta / Instagram OAuth 2.0 browser sign-in helper.
/// Users enter their username, password, and 2FA authenticator code directly on Instagram/Meta's
/// official page — InstaFleet never sees or stores raw passwords or 2FA codes.
/// </summary>
public static class OAuthLoginHelper
{
    public const string InstagramLoginScopes =
        "instagram_business_basic,instagram_business_content_publish,instagram_business_manage_comments,instagram_business_manage_insights";

    public const string FacebookBusinessScopes =
        "instagram_basic,instagram_content_publish,instagram_manage_insights,instagram_manage_comments,pages_show_list,pages_read_engagement";

    public static string GenerateCsrfState()
    {
        var bytes = RandomNumberGenerator.GetBytes(24);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string GetRedirectUri(int port) =>
        $"http://127.0.0.1:{Math.Clamp(port, 1024, 65535)}/oauth/callback";

    public static string NormalizeGraphApiVersion(string? raw, bool throwOnInvalid = false)
    {
        var v = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(v)) return "v27.0";
        if (!v.StartsWith('v') && !v.StartsWith('V') && char.IsDigit(v[0])) v = "v" + v;
        if (!System.Text.RegularExpressions.Regex.IsMatch(v, @"^[vV]\d+\.\d+$"))
        {
            if (throwOnInvalid)
                throw new GatewayException($"Invalid Graph API Version '{raw}'. Use format like 'v27.0' (no extra letters).");
            return "v27.0";
        }
        return "v" + v[1..];
    }

    public static string BuildAuthorizeUrl(
        AuthProvider provider,
        string appId,
        string redirectUri,
        string csrfState,
        string graphApiVersion = "v27.0",
        string? unifiedConfigId = null)
    {
        var ver = NormalizeGraphApiVersion(graphApiVersion);
        if (provider == AuthProvider.InstagramLoginGraph)
        {
            return $"https://api.instagram.com/oauth/authorize" +
                   $"?client_id={Uri.EscapeDataString(appId.Trim())}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&scope={Uri.EscapeDataString(InstagramLoginScopes)}" +
                   $"&response_type=code" +
                   $"&state={Uri.EscapeDataString(csrfState)}";
        }
        if (!string.IsNullOrWhiteSpace(unifiedConfigId))
        {
            return $"https://www.facebook.com/{ver}/dialog/oauth" +
                   $"?client_id={Uri.EscapeDataString(appId.Trim())}" +
                   $"&config_id={Uri.EscapeDataString(unifiedConfigId.Trim())}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&response_type=code" +
                   $"&state={Uri.EscapeDataString(csrfState)}";
        }
        return $"https://www.facebook.com/{ver}/dialog/oauth" +
               $"?client_id={Uri.EscapeDataString(appId.Trim())}" +
               $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
               $"&scope={Uri.EscapeDataString(FacebookBusinessScopes)}" +
               $"&response_type=code" +
               $"&state={Uri.EscapeDataString(csrfState)}";
    }

    /// <summary>
    /// Waits for a single loopback HTTP redirect callback on 127.0.0.1:{port}/oauth/callback,
    /// verifies CSRF state, returns the authorization code, and displays a clean success page in the browser.
    /// Zero admin rights required (uses TcpListener instead of HttpListener).
    /// </summary>
    public static async Task<string> WaitForCallbackCodeAsync(int port, string expectedState, TimeSpan timeout, CancellationToken ct)
    {
        var boundPort = Math.Clamp(port, 1024, 65535);
        using var listener = new TcpListener(IPAddress.Loopback, boundPort);
        listener.Start();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        try
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync(timeoutCts.Token).ConfigureAwait(false);
                using var stream = client.GetStream();
                var reqLine = await ReadRequestLineAsync(stream, timeoutCts.Token).ConfigureAwait(false);
                if (string.IsNullOrEmpty(reqLine)) continue;

                var parts = reqLine.Split(' ');
                if (parts.Length < 2) continue;
                var rawTarget = parts[1];
                if (!rawTarget.StartsWith("/oauth/callback", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteHtmlAsync(stream, 404, "Not Found", "Ignore this tab.").ConfigureAwait(false);
                    continue;
                }

                var qIdx = rawTarget.IndexOf('?');
                var query = ParseQueryString(qIdx >= 0 ? rawTarget[(qIdx + 1)..] : string.Empty);

                if (query.TryGetValue("error_description", out var errDesc) || query.TryGetValue("error", out errDesc))
                {
                    var safeErr = WebUtility.HtmlEncode(errDesc);
                    await WriteHtmlAsync(stream, 400, "Sign-in cancelled", $"Instagram/Meta returned: {safeErr}. You can close this tab.").ConfigureAwait(false);
                    throw new GatewayException($"OAuth cancelled or denied: {errDesc}");
                }

                query.TryGetValue("state", out var gotState);
                if (!SyncCrypto.FixedTimeEqualsHex(expectedState, gotState ?? string.Empty))
                {
                    await WriteHtmlAsync(stream, 400, "Security check failed", "OAuth state mismatch. Please retry from InstaFleet.").ConfigureAwait(false);
                    throw new GatewayException("OAuth CSRF state mismatch. Please try signing in again.");
                }

                if (!query.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
                {
                    await WriteHtmlAsync(stream, 400, "Missing code", "No authorization code received.").ConfigureAwait(false);
                    throw new GatewayException("OAuth callback did not contain an authorization code.");
                }

                // Meta sometimes appends "#_" to code in browser redirects.
                var cleanCode = code.Split('#')[0].Trim();
                await WriteHtmlAsync(stream, 200, "Connected to InstaFleet!", "Authorization complete. You can close this browser tab and return to InstaFleet.").ConfigureAwait(false);
                return cleanCode;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new GatewayException("Timed out waiting for browser sign-in. Please try again.");
        }
    }

    public static async Task<List<ResolvedProfileInfo>> ExchangeCodeAndResolveAsync(
        HttpClient http,
        AuthProvider provider,
        string appId,
        string appSecret,
        string redirectUri,
        string code,
        string graphApiVersion,
        CancellationToken ct)
    {
        var ver = NormalizeGraphApiVersion(graphApiVersion);

        if (provider == AuthProvider.InstagramLoginGraph)
        {
            // Step 1: Exchange code -> short-lived IGAA token (1h)
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = appId.Trim(),
                ["client_secret"] = appSecret.Trim(),
                ["grant_type"] = "authorization_code",
                ["redirect_uri"] = redirectUri,
                ["code"] = code
            });
            using var r1 = await http.PostAsync("https://api.instagram.com/oauth/access_token", form, ct).ConfigureAwait(false);
            var b1 = await r1.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!r1.IsSuccessStatusCode)
                throw new GatewayException(WindowsDpapiSecretProtector.Redact($"Instagram token exchange failed: {b1}", appSecret), (int)r1.StatusCode);

            string shortToken;
            using (var doc1 = JsonDocument.Parse(b1))
            {
                shortToken = ReadStr(doc1.RootElement, "access_token");
            }
            if (string.IsNullOrWhiteSpace(shortToken))
                throw new GatewayException("Instagram did not return an access token.");

            // Step 2: Exchange short-lived -> 60-day long-lived token
            var exUrl = $"https://graph.instagram.com/access_token?grant_type=ig_exchange_token&client_secret={Uri.EscapeDataString(appSecret.Trim())}&access_token={Uri.EscapeDataString(shortToken)}";
            var longToken = shortToken;
            DateTimeOffset? expiresAt = DateTimeOffset.UtcNow.AddDays(60);
            try
            {
                using var r2 = await http.GetAsync(exUrl, ct).ConfigureAwait(false);
                var b2 = await r2.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (r2.IsSuccessStatusCode)
                {
                    using var doc2 = JsonDocument.Parse(b2);
                    var lt = ReadStr(doc2.RootElement, "access_token");
                    var exp = ReadLong(doc2.RootElement, "expires_in");
                    if (!string.IsNullOrWhiteSpace(lt)) longToken = lt;
                    if (exp > 0) expiresAt = DateTimeOffset.UtcNow.AddSeconds(exp);
                }
            }
            catch { }

            // Step 3: Auto-resolve Numeric IG User ID & profile
            var profiles = await ResolveAccountsFromTokenAsync(http, provider, longToken, ver, ct).ConfigureAwait(false);
            return profiles.Select(p => new ResolvedProfileInfo
            {
                IgUserId = p.IgUserId,
                Username = p.Username,
                DisplayName = p.DisplayName,
                FollowersCount = p.FollowersCount,
                AccessToken = longToken,
                TokenExpiresAt = expiresAt,
                AuthProvider = provider
            }).ToList();
        }
        else
        {
            // Facebook Login for Business: code -> short-lived token -> 60-day token -> all linked IG Business accounts!
            var tUrl = $"https://graph.facebook.com/{ver}/oauth/access_token" +
                       $"?client_id={Uri.EscapeDataString(appId.Trim())}" +
                       $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                       $"&client_secret={Uri.EscapeDataString(appSecret.Trim())}" +
                       $"&code={Uri.EscapeDataString(code)}";
            using var r1 = await http.GetAsync(tUrl, ct).ConfigureAwait(false);
            var b1 = await r1.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!r1.IsSuccessStatusCode)
                throw new GatewayException(WindowsDpapiSecretProtector.Redact($"Facebook token exchange failed: {b1}", appSecret), (int)r1.StatusCode);

            string shortToken;
            DateTimeOffset? expiresAt = null;
            using (var doc1 = JsonDocument.Parse(b1))
            {
                shortToken = ReadStr(doc1.RootElement, "access_token");
                var exp1 = ReadLong(doc1.RootElement, "expires_in");
                if (exp1 > 0) expiresAt = DateTimeOffset.UtcNow.AddSeconds(exp1);
            }

            var longToken = shortToken;
            if (expiresAt.HasValue)
            {
                try
                {
                    var llUrl = $"https://graph.facebook.com/{ver}/oauth/access_token" +
                                $"?grant_type=fb_exchange_token&client_id={Uri.EscapeDataString(appId.Trim())}" +
                                $"&client_secret={Uri.EscapeDataString(appSecret.Trim())}" +
                                $"&fb_exchange_token={Uri.EscapeDataString(shortToken)}";
                    using var r2 = await http.GetAsync(llUrl, ct).ConfigureAwait(false);
                    var b2 = await r2.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    if (r2.IsSuccessStatusCode)
                    {
                        using var doc2 = JsonDocument.Parse(b2);
                        var lt = ReadStr(doc2.RootElement, "access_token");
                        var exp = ReadLong(doc2.RootElement, "expires_in");
                        if (!string.IsNullOrWhiteSpace(lt)) longToken = lt;
                        if (exp > 0) expiresAt = DateTimeOffset.UtcNow.AddSeconds(exp);
                    }
                }
                catch { }
            }

            var profiles = await ResolveAccountsFromTokenAsync(http, provider, longToken, ver, ct).ConfigureAwait(false);
            return profiles.Select(p => new ResolvedProfileInfo
            {
                IgUserId = p.IgUserId,
                Username = p.Username,
                DisplayName = p.DisplayName,
                FollowersCount = p.FollowersCount,
                AccessToken = longToken,
                TokenExpiresAt = expiresAt,
                AuthProvider = provider
            }).ToList();
        }
    }

    /// <summary>
    /// Auto-fetches Numeric IG User ID, username, display name, and followers from just an access token.
    /// Zero manual ID lookup required!
    /// </summary>
    public static async Task<List<ResolvedProfileInfo>> ResolveAccountsFromTokenAsync(
        HttpClient http,
        AuthProvider provider,
        string accessToken,
        string graphApiVersion,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new GatewayException("Paste an access token first.");

        var ver = NormalizeGraphApiVersion(graphApiVersion);
        var cleanTok = accessToken.Trim();

        if (provider == AuthProvider.InstagramLoginGraph)
        {
            var url = $"https://graph.instagram.com/{ver}/me?fields=user_id,username,name,followers_count&access_token={Uri.EscapeDataString(cleanTok)}";
            using var resp = await http.GetAsync(url, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new GatewayException(WindowsDpapiSecretProtector.Redact($"Could not fetch Instagram profile: {body}", cleanTok), (int)resp.StatusCode);

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var uid = ReadStr(root, "user_id");
            if (string.IsNullOrEmpty(uid)) uid = ReadStr(root, "id");
            var uname = ReadStr(root, "username");
            var name = ReadStr(root, "name");
            if (string.IsNullOrEmpty(uid))
                throw new GatewayException("Meta API did not return user_id for this token.");

            return
            [
                new ResolvedProfileInfo
                {
                    IgUserId = uid,
                    Username = uname,
                    DisplayName = string.IsNullOrWhiteSpace(name) ? uname : name,
                    FollowersCount = ReadLong(root, "followers_count"),
                    AccessToken = cleanTok,
                    AuthProvider = provider
                }
            ];
        }
        else
        {
            // Support BOTH Meta v27.0 Unified Login SUAT tokens (/me/assigned_instagram_accounts)
            // AND classic Facebook Page tokens (/me/accounts), following paging.next up to 10 pages (1,000 accounts).
            var list = new List<ResolvedProfileInfo>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var assignedError = string.Empty;

            try
            {
                var nextAssigned = $"https://graph.facebook.com/{ver}/me/assigned_instagram_accounts?fields=id,username,name,followers_count&limit=100&access_token={Uri.EscapeDataString(cleanTok)}";
                var pages = 0;
                while (!string.IsNullOrWhiteSpace(nextAssigned) && pages < 10)
                {
                    pages++;
                    using var resp = await http.GetAsync(nextAssigned, ct).ConfigureAwait(false);
                    var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        assignedError = WindowsDpapiSecretProtector.Redact(body, cleanTok);
                        break;
                    }
                    nextAssigned = string.Empty;
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var ig in data.EnumerateArray())
                        {
                            var id = ReadStr(ig, "id");
                            var uname = ReadStr(ig, "username");
                            var name = ReadStr(ig, "name");
                            if (string.IsNullOrEmpty(id) || !seenIds.Add(id)) continue;
                            list.Add(new ResolvedProfileInfo
                            {
                                IgUserId = id,
                                Username = uname,
                                DisplayName = string.IsNullOrWhiteSpace(name) ? uname : name,
                                FollowersCount = ReadLong(ig, "followers_count"),
                                AccessToken = cleanTok,
                                AuthProvider = provider
                            });
                        }
                    }
                    nextAssigned = ReadTrustedNextUrl(doc.RootElement);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                assignedError = WindowsDpapiSecretProtector.Redact(ex.Message, cleanTok);
            }

            if (list.Count > 0)
                return list;

            // Fall back to classic Facebook Pages -> instagram_business_account
            var nextUrl = $"https://graph.facebook.com/{ver}/me/accounts?fields=name,instagram_business_account{{id,username,name,followers_count}}&limit=100&access_token={Uri.EscapeDataString(cleanTok)}";
            var pagesFetched = 0;

            while (!string.IsNullOrWhiteSpace(nextUrl) && pagesFetched < 10)
            {
                pagesFetched++;
                using var resp = await http.GetAsync(nextUrl, ct).ConfigureAwait(false);
                var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    var detail = WindowsDpapiSecretProtector.Redact($"Could not fetch linked Instagram Business accounts: {body}", cleanTok);
                    if (!string.IsNullOrWhiteSpace(assignedError))
                        detail += $" (Unified Login lookup also returned: {assignedError})";
                    throw new GatewayException(detail, (int)resp.StatusCode);
                }

                nextUrl = string.Empty;
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                {
                    foreach (var page in data.EnumerateArray())
                    {
                        if (!page.TryGetProperty("instagram_business_account", out var ig) || ig.ValueKind != JsonValueKind.Object)
                            continue;
                        var id = ReadStr(ig, "id");
                        var uname = ReadStr(ig, "username");
                        var name = ReadStr(ig, "name");
                        if (string.IsNullOrEmpty(id) || !seenIds.Add(id)) continue;
                        list.Add(new ResolvedProfileInfo
                        {
                            IgUserId = id,
                            Username = uname,
                            DisplayName = string.IsNullOrWhiteSpace(name) ? uname : name,
                            FollowersCount = ReadLong(ig, "followers_count"),
                            AccessToken = cleanTok,
                            AuthProvider = provider
                        });
                    }
                }
                nextUrl = ReadTrustedNextUrl(doc.RootElement);
            }
            if (list.Count == 0)
                throw new GatewayException("No Instagram Business/Creator accounts were found on this token (checked both /me/assigned_instagram_accounts and /me/accounts). You can also enter the Numeric IG User ID + Username manually and click Connect.");
            return list;
        }
    }

    private static string ReadTrustedNextUrl(JsonElement root)
    {
        if (root.TryGetProperty("paging", out var paging) &&
            paging.TryGetProperty("next", out var nextProp) &&
            nextProp.ValueKind == JsonValueKind.String)
        {
            var candidate = nextProp.GetString() ?? string.Empty;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var nextUri) &&
                nextUri.Scheme == Uri.UriSchemeHttps &&
                (nextUri.Host.Equals("facebook.com", StringComparison.OrdinalIgnoreCase) ||
                 nextUri.Host.EndsWith(".facebook.com", StringComparison.OrdinalIgnoreCase)))
            {
                return candidate;
            }
        }
        return string.Empty;
    }

    public static string ExtractCodeFromInput(string rawInput)
    {
        var trimmed = (rawInput ?? string.Empty).Trim();
        var qIdx = trimmed.IndexOf('?');
        if (qIdx >= 0)
        {
            var query = ParseQueryString(trimmed[(qIdx + 1)..]);
            if (query.TryGetValue("code", out var parsed) && !string.IsNullOrWhiteSpace(parsed))
                return parsed.Split('#')[0].Trim();
        }
        return trimmed.Split('#')[0].Trim();
    }

    private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var ms = new MemoryStream();
        var one = new byte[1];
        while (ms.Length < 8192)
        {
            var r = await stream.ReadAsync(one.AsMemory(0, 1), ct).ConfigureAwait(false);
            if (r == 0) break;
            if (one[0] == '\n') break;
            if (one[0] != '\r') ms.WriteByte(one[0]);
        }
        return Encoding.ASCII.GetString(ms.ToArray());
    }

    private static async Task WriteHtmlAsync(NetworkStream stream, int code, string title, string message)
    {
        var html = $"<!doctype html><html><head><meta charset='utf-8'><title>{title}</title></head>" +
                   $"<body style='background:#0D1117;color:#EDF2F7;font-family:Segoe UI,sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0'>" +
                   $"<div style='background:#141922;border:1px solid #252D3A;border-radius:14px;padding:32px;max-width:420px;text-align:center'>" +
                   $"<h2 style='margin-top:0;color:{(code == 200 ? "#2EA043" : "#F85149")}'>{title}</h2>" +
                   $"<p style='color:#9BA6B4;line-height:1.5'>{message}</p></div></body></html>";
        var body = Encoding.UTF8.GetBytes(html);
        var header = $"HTTP/1.1 {code} {(code == 200 ? "OK" : "Error")}\r\n" +
                     $"Content-Type: text/html; charset=utf-8\r\n" +
                     $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header)).ConfigureAwait(false);
        await stream.WriteAsync(body).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    private static Dictionary<string, string> ParseQueryString(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..idx].Replace('+', ' '));
            var v = Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' '));
            dict[k] = v;
        }
        return dict;
    }

    private static string ReadStr(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty) : string.Empty;

    private static long ReadLong(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : 0;
}
