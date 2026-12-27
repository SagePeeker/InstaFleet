using System.Net.Http.Headers;
using System.Text.Json;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class MetaGraphInstagramGateway : IInstagramGateway
{
    private readonly HttpClient _http;
    private readonly Func<AppSettings> _settingsProvider;

    public MetaGraphInstagramGateway(HttpClient http, Func<AppSettings> settingsProvider)
    {
        _http = http;
        _settingsProvider = settingsProvider;
    }

    private string BaseHost(AuthProvider provider) =>
        provider == AuthProvider.InstagramLoginGraph
            ? "https://graph.instagram.com"
            : "https://graph.facebook.com";

    private string ApiVersion()
    {
        var ver = _settingsProvider().GraphApiVersion.Trim();
        if (string.IsNullOrWhiteSpace(ver)) return "v27.0";
        return ver.StartsWith('v') ? ver : $"v{ver}";
    }

    private string BuildUrl(AuthProvider provider, string pathAndQuery)
    {
        var cleanPath = pathAndQuery.StartsWith('/') ? pathAndQuery : "/" + pathAndQuery;
        return $"{BaseHost(provider)}/{ApiVersion()}{cleanPath}";
    }

    public async Task<string> TestConnectionAsync(InstagramAccount account, string accessToken, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var fields = account.AuthProvider == AuthProvider.InstagramLoginGraph
            ? "user_id,username,name,followers_count,media_count"
            : "id,username,name,followers_count,media_count";
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}?fields={fields}&access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, _) = await SendJsonAsync(HttpMethod.Get, url, null, accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            var username = ReadString(doc.RootElement, "username");
            var followers = ReadLong(doc.RootElement, "followers_count");
            return $"Connected as @{username} ({followers:N0} followers) via {ApiVersion()}.";
        }
    }

    public async Task<AccountSyncResult> SyncAccountAsync(InstagramAccount account, string accessToken, int recentMediaLimit, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var profileFields = account.AuthProvider == AuthProvider.InstagramLoginGraph
            ? "user_id,username,name,biography,website,profile_picture_url,followers_count,follows_count,media_count"
            : "id,username,name,biography,website,profile_picture_url,followers_count,follows_count,media_count";

        var profileUrl = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}?fields={profileFields}&access_token={Uri.EscapeDataString(accessToken)}");
        var (profileDoc, rl1) = await SendJsonAsync(HttpMethod.Get, profileUrl, null, accessToken, ct).ConfigureAwait(false);

        string igUserId;
        string username;
        string displayName;
        string bio;
        string website;
        string pic;
        long followers;
        long follows;
        long mediaCount;

        using (profileDoc)
        {
            var root = profileDoc.RootElement;
            igUserId = ReadString(root, "user_id");
            if (string.IsNullOrEmpty(igUserId)) igUserId = ReadString(root, "id");
            if (string.IsNullOrEmpty(igUserId)) igUserId = account.IgUserId;
            username = ReadString(root, "username");
            displayName = ReadString(root, "name");
            bio = ReadString(root, "biography");
            website = ReadString(root, "website");
            pic = ReadString(root, "profile_picture_url");
            followers = ReadLong(root, "followers_count");
            follows = ReadLong(root, "follows_count");
            mediaCount = ReadLong(root, "media_count");
        }

        var quota = await CheckPublishingLimitAsync(account, accessToken, ct).ConfigureAwait(false);

        var limit = Math.Clamp(recentMediaLimit, 1, 50);
        var mediaFields = "id,caption,media_type,media_product_type,permalink,timestamp,like_count,comments_count";
        var mediaUrl = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}/media?fields={mediaFields}&limit={limit}&access_token={Uri.EscapeDataString(accessToken)}");
        var (mediaDoc, rl2) = await SendJsonAsync(HttpMethod.Get, mediaUrl, null, accessToken, ct).ConfigureAwait(false);

        var posts = new List<MediaPostRecord>();
        var comments = new List<CommentRecord>();

        using (mediaDoc)
        {
            if (mediaDoc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                {
                    var mediaId = ReadString(item, "id");
                    var post = new MediaPostRecord
                    {
                        AccountId = account.Id,
                        AccountUsername = string.IsNullOrEmpty(username) ? account.Username : username,
                        AccountGroup = account.Group,
                        Mode = AccountMode.Live,
                        IgMediaId = mediaId,
                        Caption = ReadString(item, "caption"),
                        MediaType = ReadString(item, "media_type"),
                        MediaProductType = ReadString(item, "media_product_type"),
                        Permalink = ReadString(item, "permalink"),
                        Likes = ReadLong(item, "like_count"),
                        CommentsCount = ReadLong(item, "comments_count"),
                        Timestamp = ReadDate(item, "timestamp") ?? DateTimeOffset.UtcNow,
                        FetchedAt = DateTimeOffset.UtcNow
                    };

                    // Fetch post-level insights (best-effort; some media types restrict certain metrics).
                    await PopulateInsightsBestEffortAsync(account.AuthProvider, accessToken, post, ct).ConfigureAwait(false);

                    post.TotalInteractions = post.TotalInteractions > 0
                        ? post.TotalInteractions
                        : post.Likes + post.CommentsCount + post.Shares + post.Saves;

                    var denom = post.Reach > 0 ? post.Reach : (followers > 0 ? followers : 0);
                    post.EngagementRate = denom > 0 ? Math.Round((double)post.TotalInteractions / denom * 100.0, 2) : 0;

                    posts.Add(post);

                    if (post.CommentsCount > 0 && comments.Count < 100)
                    {
                        try
                        {
                            var postComments = await FetchCommentsAsync(account, accessToken, mediaId, post.CaptionSnippet, ct).ConfigureAwait(false);
                            comments.AddRange(postComments);
                        }
                        catch (GatewayException)
                        {
                            // Keep sync succeeding if comment permission wasn't granted on a token.
                        }
                    }
                }
            }
        }

        var maxUsage = Math.Max(rl1.MaxPercent, Math.Max(rl2.MaxPercent, quota.RateLimit?.MaxPercent ?? 0));
        return new AccountSyncResult
        {
            IgUserId = igUserId,
            Username = username,
            DisplayName = displayName,
            Biography = bio,
            Website = website,
            ProfilePictureUrl = pic,
            FollowersCount = followers,
            FollowsCount = follows,
            MediaCount = mediaCount,
            QuotaUsed = quota.QuotaUsed,
            QuotaTotal = quota.QuotaTotal,
            AppUsagePercent = maxUsage,
            RecentMedia = posts,
            Comments = comments
        };
    }

    private async Task PopulateInsightsBestEffortAsync(AuthProvider provider, string accessToken, MediaPostRecord post, CancellationToken ct)
    {
        var metrics = string.Equals(post.MediaProductType, "REELS", StringComparison.OrdinalIgnoreCase)
            ? "views,reach,saved,shares,total_interactions,reels_skip_rate"
            : "views,reach,saved,shares,total_interactions";

        try
        {
            var url = BuildUrl(provider, $"/{Uri.EscapeDataString(post.IgMediaId)}/insights?metric={metrics}&access_token={Uri.EscapeDataString(accessToken)}");
            var (doc, _) = await SendJsonAsync(HttpMethod.Get, url, null, accessToken, ct).ConfigureAwait(false);
            using (doc)
            {
                ApplyInsightsJson(doc.RootElement, post);
            }
        }
        catch (GatewayException ex) when (ex.MetaErrorCode is 100 or 10 || ex.HttpStatusCode == 400)
        {
            // Fallback to minimal universal metrics if reels_skip_rate or a field isn't supported for this media/version.
            try
            {
                var fallbackUrl = BuildUrl(provider, $"/{Uri.EscapeDataString(post.IgMediaId)}/insights?metric=views,reach,saved,shares&access_token={Uri.EscapeDataString(accessToken)}");
                var (doc, _) = await SendJsonAsync(HttpMethod.Get, fallbackUrl, null, accessToken, ct).ConfigureAwait(false);
                using (doc)
                {
                    ApplyInsightsJson(doc.RootElement, post);
                }
            }
            catch { }
        }
    }

    private static void ApplyInsightsJson(JsonElement root, MediaPostRecord post)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return;
        foreach (var metric in data.EnumerateArray())
        {
            var name = ReadString(metric, "name");
            if (!metric.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array || values.GetArrayLength() == 0)
                continue;
            var valElem = values[0];
            if (!valElem.TryGetProperty("value", out var v)) continue;
            switch (name)
            {
                case "views":
                    post.Views = ReadScalarLong(v);
                    break;
                case "reach":
                    post.Reach = ReadScalarLong(v);
                    break;
                case "saved":
                    post.Saves = ReadScalarLong(v);
                    break;
                case "shares":
                    post.Shares = ReadScalarLong(v);
                    break;
                case "total_interactions":
                    post.TotalInteractions = ReadScalarLong(v);
                    break;
                case "reels_skip_rate":
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var skip))
                        post.ReelsSkipRate = Math.Round(skip, 2);
                    break;
            }
        }
    }

    public async Task<QuotaCheckResult> CheckPublishingLimitAsync(InstagramAccount account, string accessToken, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}/content_publishing_limit?fields=quota_usage,config&access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, rl) = await SendJsonAsync(HttpMethod.Get, url, null, accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            var used = 0;
            var total = _settingsProvider().DefaultPublishQuotaFallback;
            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
            {
                var first = data[0];
                used = (int)ReadLong(first, "quota_usage");
                if (first.TryGetProperty("config", out var cfg) && cfg.ValueKind == JsonValueKind.Object)
                {
                    var q = (int)ReadLong(cfg, "quota_total");
                    if (q > 0) total = q;
                }
            }
            return new QuotaCheckResult { QuotaUsed = used, QuotaTotal = total, RateLimit = rl };
        }
    }

    public async Task<ContainerCreationResult> CreateContainerAsync(InstagramAccount account, string accessToken, CreateContainerRequest request, CancellationToken ct)
    {
        EnsureToken(accessToken);

        var form = new Dictionary<string, string>
        {
            ["access_token"] = accessToken
        };

        var isResumable = request.SourceType == MediaSourceType.LocalFile;
        if (isResumable)
        {
            if (account.AuthProvider != AuthProvider.FacebookBusinessGraph)
                throw new GatewayException(
                    "Local file resumable upload requires Facebook Login for Business (graph.facebook.com). Switch this account to Facebook Login or supply a public HTTPS media URL.",
                    httpStatusCode: 400);

            if (request.MediaKind == MediaKind.Image)
                throw new GatewayException(
                    "Meta's Content Publishing API requires a publicly accessible HTTPS image_url for IMAGE posts.",
                    httpStatusCode: 400);

            form["upload_type"] = "resumable";
            form["media_type"] = request.MediaKind == MediaKind.Story ? "STORIES" : "REELS";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.PublicMediaUrl))
                throw new GatewayException("Public HTTPS media URL is required.", httpStatusCode: 400);

            if (request.MediaKind == MediaKind.Image)
            {
                form["image_url"] = request.PublicMediaUrl;
            }
            else if (request.MediaKind == MediaKind.Story)
            {
                form["media_type"] = "STORIES";
                form["video_url"] = request.PublicMediaUrl;
            }
            else if (request.MediaKind == MediaKind.Video)
            {
                form["media_type"] = "REELS"; // Meta unified video publishing under REELS
                form["video_url"] = request.PublicMediaUrl;
            }
            else
            {
                form["media_type"] = "REELS";
                form["video_url"] = request.PublicMediaUrl;
            }
        }

        if (request.MediaKind != MediaKind.Story)
        {
            if (!string.IsNullOrWhiteSpace(request.Caption))
                form["caption"] = request.Caption;
            if (request.MediaKind is MediaKind.Reels or MediaKind.Video)
                form["share_to_feed"] = request.ShareToFeed ? "true" : "false";
            if (!string.IsNullOrWhiteSpace(request.CoverUrl))
                form["cover_url"] = request.CoverUrl;
            if (request.ThumbOffsetMs > 0)
                form["thumb_offset"] = request.ThumbOffsetMs.ToString();
        }

        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}/media");
        using var content = new FormUrlEncodedContent(form);
        var (doc, rl) = await SendJsonAsync(HttpMethod.Post, url, content, accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            var id = ReadString(doc.RootElement, "id");
            var uri = ReadString(doc.RootElement, "uri");
            if (string.IsNullOrWhiteSpace(id))
                throw new GatewayException("Meta Graph API did not return a container ID.");
            if (isResumable && string.IsNullOrWhiteSpace(uri))
                uri = $"https://rupload.facebook.com/ig-api-upload/{ApiVersion()}/{id}";

            return new ContainerCreationResult { ContainerId = id, UploadUri = uri, RateLimit = rl };
        }
    }

    public async Task UploadResumableVideoAsync(
        InstagramAccount account,
        string accessToken,
        string uploadUri,
        string localFilePath,
        long startOffset,
        int chunkSizeBytes,
        Action<long, long>? onProgress,
        CancellationToken ct)
    {
        EnsureToken(accessToken);
        if (!File.Exists(localFilePath))
            throw new GatewayException($"Local video file missing: {localFilePath}");

        var fileInfo = new FileInfo(localFilePath);
        var totalSize = fileInfo.Length;
        var chunkSize = Math.Clamp(chunkSizeBytes, 512 * 1024, 32 * 1024 * 1024);

        using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var offset = Math.Clamp(startOffset, 0, totalSize);
        if (offset > 0)
            fs.Seek(offset, SeekOrigin.Begin);

        var buffer = new byte[chunkSize];
        while (offset < totalSize)
        {
            ct.ThrowIfCancellationRequested();
            var toRead = (int)Math.Min(buffer.Length, totalSize - offset);
            var read = await fs.ReadAsync(buffer.AsMemory(0, toRead), ct).ConfigureAwait(false);
            if (read <= 0) break;

            using var req = new HttpRequestMessage(HttpMethod.Post, uploadUri);
            req.Headers.TryAddWithoutValidation("Authorization", $"OAuth {accessToken}");
            req.Headers.TryAddWithoutValidation("offset", offset.ToString());
            req.Headers.TryAddWithoutValidation("file_size", totalSize.ToString());

            var byteContent = new ByteArrayContent(buffer, 0, read);
            byteContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            req.Content = byteContent;

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                ThrowGraphError((int)resp.StatusCode, body, resp, accessToken);
            }

            offset += read;
            onProgress?.Invoke(offset, totalSize);
        }
    }

    public async Task<ContainerStatusResult> GetContainerStatusAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(containerId)}?fields=status_code,status&access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, rl) = await SendJsonAsync(HttpMethod.Get, url, null, accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            return new ContainerStatusResult
            {
                StatusCode = ReadString(doc.RootElement, "status_code"),
                StatusMessage = ReadString(doc.RootElement, "status"),
                RateLimit = rl
            };
        }
    }

    public async Task<PublishResult> PublishContainerAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(account.IgUserId)}/media_publish");
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["creation_id"] = containerId,
            ["access_token"] = accessToken
        });
        var (doc, rl) = await SendJsonAsync(HttpMethod.Post, url, content, accessToken, ct).ConfigureAwait(false);
        string mediaId;
        using (doc)
        {
            mediaId = ReadString(doc.RootElement, "id");
        }

        // Best-effort fetch of live permalink so the user can verify the exact post.
        var permalink = string.Empty;
        if (!string.IsNullOrEmpty(mediaId))
        {
            try
            {
                var pUrl = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(mediaId)}?fields=permalink&access_token={Uri.EscapeDataString(accessToken)}");
                var (pDoc, _) = await SendJsonAsync(HttpMethod.Get, pUrl, null, accessToken, ct).ConfigureAwait(false);
                using (pDoc)
                {
                    permalink = ReadString(pDoc.RootElement, "permalink");
                }
            }
            catch { }
        }

        return new PublishResult { MediaId = mediaId, Permalink = permalink, RateLimit = rl };
    }

    public async Task<List<CommentRecord>> FetchCommentsAsync(InstagramAccount account, string accessToken, string igMediaId, string mediaCaptionSnippet, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var fields = "id,text,username,timestamp,hidden,like_count,replies{id,text,username,timestamp,hidden}";
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(igMediaId)}/comments?fields={fields}&limit=50&access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, _) = await SendJsonAsync(HttpMethod.Get, url, null, accessToken, ct).ConfigureAwait(false);
        var list = new List<CommentRecord>();
        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var item in data.EnumerateArray())
            {
                var replies = new List<CommentReplyRecord>();
                var hasOwnerReply = false;
                if (item.TryGetProperty("replies", out var repWrap) &&
                    repWrap.TryGetProperty("data", out var repArr) &&
                    repArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var rep in repArr.EnumerateArray())
                    {
                        var repAuthor = ReadString(rep, "username");
                        if (string.Equals(repAuthor, account.Username, StringComparison.OrdinalIgnoreCase))
                            hasOwnerReply = true;
                        replies.Add(new CommentReplyRecord
                        {
                            IgCommentId = ReadString(rep, "id"),
                            AuthorUsername = repAuthor,
                            Text = ReadString(rep, "text"),
                            Timestamp = ReadDate(rep, "timestamp") ?? DateTimeOffset.UtcNow,
                            IsHidden = ReadBool(rep, "hidden")
                        });
                    }
                }

                list.Add(new CommentRecord
                {
                    AccountId = account.Id,
                    AccountUsername = account.Username,
                    AccountGroup = account.Group,
                    Mode = AccountMode.Live,
                    IgCommentId = ReadString(item, "id"),
                    IgMediaId = igMediaId,
                    MediaCaptionSnippet = mediaCaptionSnippet,
                    AuthorUsername = ReadString(item, "username"),
                    Text = ReadString(item, "text"),
                    Timestamp = ReadDate(item, "timestamp") ?? DateTimeOffset.UtcNow,
                    IsHidden = ReadBool(item, "hidden"),
                    LikeCount = (int)ReadLong(item, "like_count"),
                    HasOwnerReply = hasOwnerReply,
                    Replies = replies
                });
            }
        }
        return list;
    }

    public async Task<string> ReplyToCommentAsync(InstagramAccount account, string accessToken, string igCommentId, string message, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(igCommentId)}/replies");
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["message"] = message,
            ["access_token"] = accessToken
        });
        var (doc, _) = await SendJsonAsync(HttpMethod.Post, url, content, accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            return ReadString(doc.RootElement, "id");
        }
    }

    public async Task SetCommentHiddenAsync(InstagramAccount account, string accessToken, string igCommentId, bool hide, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(igCommentId)}");
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["hide"] = hide ? "true" : "false",
            ["access_token"] = accessToken
        });
        var (doc, _) = await SendJsonAsync(HttpMethod.Post, url, content, accessToken, ct).ConfigureAwait(false);
        doc.Dispose();
    }

    public async Task DeleteCommentAsync(InstagramAccount account, string accessToken, string igCommentId, CancellationToken ct)
    {
        EnsureToken(accessToken);
        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(igCommentId)}?access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, _) = await SendJsonAsync(HttpMethod.Delete, url, null, accessToken, ct).ConfigureAwait(false);
        doc.Dispose();
    }

    public async Task DeleteMediaAsync(InstagramAccount account, string accessToken, string igMediaId, CancellationToken ct)
    {
        EnsureToken(accessToken);
        if (account.AuthProvider != AuthProvider.FacebookBusinessGraph)
            throw new GatewayException("Media deletion requires Facebook Login for Business permissions via graph.facebook.com.", 400);

        var url = BuildUrl(account.AuthProvider, $"/{Uri.EscapeDataString(igMediaId)}?access_token={Uri.EscapeDataString(accessToken)}");
        var (doc, _) = await SendJsonAsync(HttpMethod.Delete, url, null, accessToken, ct).ConfigureAwait(false);
        doc.Dispose();
    }

    public async Task<TokenExchangeResult> RefreshLongLivedTokenAsync(InstagramAccount account, string accessToken, string? appId, string? appSecret, CancellationToken ct)
    {
        EnsureToken(accessToken);
        string url;
        if (account.AuthProvider == AuthProvider.InstagramLoginGraph)
        {
            url = $"https://graph.instagram.com/refresh_access_token?grant_type=ig_refresh_token&access_token={Uri.EscapeDataString(accessToken)}";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret))
                throw new GatewayException("Meta App ID and App Secret are required in Settings to exchange Facebook Business long-lived tokens.");

            url = BuildUrl(
                AuthProvider.FacebookBusinessGraph,
                $"/oauth/access_token?grant_type=fb_exchange_token&client_id={Uri.EscapeDataString(appId)}&client_secret={Uri.EscapeDataString(appSecret)}&fb_exchange_token={Uri.EscapeDataString(accessToken)}");
        }

        var (doc, _) = await SendJsonAsync(HttpMethod.Get, url, null, appSecret ?? accessToken, ct).ConfigureAwait(false);
        using (doc)
        {
            var newToken = ReadString(doc.RootElement, "access_token");
            var expiresIn = ReadLong(doc.RootElement, "expires_in");
            if (string.IsNullOrWhiteSpace(newToken))
                throw new GatewayException("Meta API did not return a refreshed access token.");

            return new TokenExchangeResult
            {
                AccessToken = newToken,
                ExpiresAt = expiresIn > 0 ? DateTimeOffset.UtcNow.AddSeconds(expiresIn) : DateTimeOffset.UtcNow.AddDays(60)
            };
        }
    }

    private async Task<(JsonDocument Doc, RateLimitSnapshot RateLimit)> SendJsonAsync(
        HttpMethod method, string url, HttpContent? content, string secretToRedact, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, url) { Content = content };
        try
        {
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var rl = RateLimitParser.ParseHeaders(resp.Headers);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                ThrowGraphError((int)resp.StatusCode, body, resp, secretToRedact, rl.EstimatedMinutesToRegain);
            }

            return (JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body), rl);
        }
        catch (GatewayException)
        {
            throw;
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new GatewayException("Request timed out contacting Meta Graph API.", httpStatusCode: 408, innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new GatewayException(
                WindowsDpapiSecretProtector.Redact($"Network error contacting Meta Graph API: {ex.Message}", secretToRedact),
                httpStatusCode: (int?)ex.StatusCode,
                innerException: ex);
        }
    }

    private static void ThrowGraphError(int statusCode, string body, HttpResponseMessage resp, string secretToRedact, int? estMinutes = null)
    {
        int? retryAfter = null;
        if (resp.Headers.RetryAfter?.Delta is { } delta)
            retryAfter = (int)Math.Ceiling(delta.TotalSeconds);

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                var msg = ReadString(err, "message");
                var code = err.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci) ? ci : (int?)null;
                var subcode = err.TryGetProperty("error_subcode", out var sc) && sc.TryGetInt32(out var sci) ? sci : (int?)null;
                var trace = ReadString(err, "fbtrace_id");
                throw new GatewayException(
                    WindowsDpapiSecretProtector.Redact(string.IsNullOrWhiteSpace(msg) ? $"Meta Graph API HTTP {statusCode}" : msg, secretToRedact),
                    httpStatusCode: statusCode,
                    metaErrorCode: code,
                    metaErrorSubcode: subcode,
                    fbTraceId: trace,
                    estimatedMinutesToRegain: estMinutes,
                    retryAfterSeconds: retryAfter);
            }
        }
        catch (GatewayException) { throw; }
        catch { }

        throw new GatewayException(
            WindowsDpapiSecretProtector.Redact($"Meta Graph API returned HTTP {statusCode}: {(body.Length > 240 ? body[..240] : body)}", secretToRedact),
            httpStatusCode: statusCode,
            estimatedMinutesToRegain: estMinutes,
            retryAfterSeconds: retryAfter);
    }

    private static void EnsureToken(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new GatewayException("Access token is empty or could not be decrypted on this Windows user account.", metaErrorCode: 190);
    }

    private static string ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty) : string.Empty;

    private static long ReadLong(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) ? ReadScalarLong(v) : 0;

    private static long ReadScalarLong(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return (long)Math.Round(d);
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out var s)) return s;
        return 0;
    }

    private static bool ReadBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False && v.GetBoolean();

    private static DateTimeOffset? ReadDate(JsonElement el, string name)
    {
        var raw = ReadString(el, name);
        return DateTimeOffset.TryParse(raw, out var dto) ? dto : null;
    }
}
