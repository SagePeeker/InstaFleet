using System.Collections.Concurrent;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

/// <summary>
/// Zero-network sandbox simulator clearly tagged [DEMO].
/// Lets users stress-test 100-account bulk publishing, retries, quota checks, and comment actions safely.
/// </summary>
public sealed class DemoInstagramGateway : IInstagramGateway
{
    private readonly ConcurrentDictionary<string, int> _containerPollCounts = new();
    private readonly ConcurrentDictionary<string, int> _transientFailuresLeft = new();
    private readonly TimeSpan _stepDelay;

    public DemoInstagramGateway(TimeSpan? stepDelay = null)
    {
        _stepDelay = stepDelay ?? TimeSpan.FromMilliseconds(140);
    }

    public async Task<string> TestConnectionAsync(InstagramAccount account, string accessToken, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        return $"[DEMO] Simulated connection OK for {account.Handle} ({account.FollowersCount:N0} followers).";
    }

    public async Task<AccountSyncResult> SyncAccountAsync(InstagramAccount account, string accessToken, int recentMediaLimit, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        var rng = Random.Shared;
        var viewsBump = rng.Next(120, 2400);
        var likesBump = rng.Next(12, Math.Max(20, viewsBump / 8));
        var commentsBump = rng.Next(0, Math.Max(2, likesBump / 12));

        var post = new MediaPostRecord
        {
            AccountId = account.Id,
            AccountUsername = account.Username,
            AccountGroup = account.Group,
            Mode = AccountMode.Demo,
            IgMediaId = $"demo_media_{Random.Shared.Next(100000, 999999)}",
            Caption = $"[DEMO] Recent reel highlight on {account.Handle} #reels",
            MediaType = "VIDEO",
            MediaProductType = "REELS",
            Permalink = $"https://www.instagram.com/{account.Username}/",
            Timestamp = DateTimeOffset.UtcNow.AddMinutes(-rng.Next(20, 1200)),
            Views = viewsBump,
            Reach = (long)(viewsBump * 0.78),
            Likes = likesBump,
            CommentsCount = commentsBump,
            Shares = rng.Next(1, Math.Max(2, likesBump / 10)),
            Saves = rng.Next(1, Math.Max(2, likesBump / 9)),
            ReelsSkipRate = Math.Round(18 + rng.NextDouble() * 34, 1),
            FetchedAt = DateTimeOffset.UtcNow
        };
        post.TotalInteractions = post.Likes + post.CommentsCount + post.Shares + post.Saves;
        post.EngagementRate = post.Reach > 0 ? Math.Round((double)post.TotalInteractions / post.Reach * 100, 2) : 0;

        return new AccountSyncResult
        {
            IgUserId = account.IgUserId,
            Username = account.Username,
            DisplayName = account.DisplayName,
            Biography = account.Biography,
            Website = account.Website,
            FollowersCount = account.FollowersCount + rng.Next(0, 18),
            FollowsCount = account.FollowsCount,
            MediaCount = account.MediaCount,
            QuotaUsed = account.QuotaUsed,
            QuotaTotal = account.QuotaTotal,
            AppUsagePercent = rng.Next(8, 38),
            RecentMedia = [post],
            Comments = []
        };
    }

    public async Task<QuotaCheckResult> CheckPublishingLimitAsync(InstagramAccount account, string accessToken, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        return new QuotaCheckResult
        {
            QuotaUsed = account.QuotaUsed,
            QuotaTotal = account.QuotaTotal > 0 ? account.QuotaTotal : 100,
            RateLimit = new RateLimitSnapshot { CallCountPercent = Random.Shared.Next(5, 42) }
        };
    }

    public async Task<ContainerCreationResult> CreateContainerAsync(InstagramAccount account, string accessToken, CreateContainerRequest request, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);

        // Simulate realistic token-expired account behavior if marked NeedsReauth.
        if (account.Health == AccountHealth.NeedsReauth)
            throw new GatewayException("[DEMO] Access token expired (simulated Meta error 190).", 401, 190, 463);

        // Simulate occasional transient hiccup on ~5% of accounts so users see retry recovery in action.
        var key = $"{account.Id}:create";
        if (!_transientFailuresLeft.ContainsKey(key) && Math.Abs(account.Username.GetHashCode()) % 23 == 0)
        {
            _transientFailuresLeft[key] = 1;
        }
        if (_transientFailuresLeft.TryGetValue(key, out var left) && left > 0)
        {
            _transientFailuresLeft[key] = left - 1;
            throw new GatewayException("[DEMO] Transient upstream timeout (simulated HTTP 503).", 503, 2);
        }

        var containerId = $"demo_cnt_{Guid.NewGuid().ToString("N")[..12]}";
        return new ContainerCreationResult
        {
            ContainerId = containerId,
            UploadUri = request.SourceType == MediaSourceType.LocalFile
                ? $"demo://rupload/{containerId}"
                : null,
            RateLimit = new RateLimitSnapshot { CallCountPercent = Random.Shared.Next(10, 48) }
        };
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
        var total = File.Exists(localFilePath) ? new FileInfo(localFilePath).Length : 10_000_000L;
        if (total <= 0) total = 10_000_000L;
        for (var step = 1; step <= 4; step++)
        {
            await Delay(ct).ConfigureAwait(false);
            var sent = (long)(total * (step / 4.0));
            onProgress?.Invoke(sent, total);
        }
    }

    public async Task<ContainerStatusResult> GetContainerStatusAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        var count = _containerPollCounts.AddOrUpdate(containerId, 1, (_, c) => c + 1);
        if (count < 2)
            return new ContainerStatusResult { StatusCode = "IN_PROGRESS", StatusMessage = "[DEMO] Encoding video..." };

        return new ContainerStatusResult { StatusCode = "FINISHED", StatusMessage = "[DEMO] Ready to publish" };
    }

    public async Task<PublishResult> PublishContainerAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        var id = $"demo_post_{Random.Shared.Next(1000000, 9999999)}";
        return new PublishResult
        {
            MediaId = id,
            Permalink = $"https://www.instagram.com/reel/{id}/",
            RateLimit = new RateLimitSnapshot { CallCountPercent = Random.Shared.Next(12, 52) }
        };
    }

    public async Task<List<CommentRecord>> FetchCommentsAsync(InstagramAccount account, string accessToken, string igMediaId, string mediaCaptionSnippet, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        return
        [
            new CommentRecord
            {
                AccountId = account.Id,
                AccountUsername = account.Username,
                AccountGroup = account.Group,
                Mode = AccountMode.Demo,
                IgCommentId = $"demo_cmt_{Random.Shared.Next(100000, 999999)}",
                IgMediaId = igMediaId,
                MediaCaptionSnippet = mediaCaptionSnippet,
                AuthorUsername = "maya.creates",
                Text = "[DEMO] Love the pacing on this one! Where can I find the full guide?",
                Timestamp = DateTimeOffset.UtcNow.AddMinutes(-Random.Shared.Next(5, 180)),
                LikeCount = Random.Shared.Next(2, 42)
            }
        ];
    }

    public async Task<string> ReplyToCommentAsync(InstagramAccount account, string accessToken, string igCommentId, string message, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        return $"demo_rep_{Random.Shared.Next(100000, 999999)}";
    }

    public Task SetCommentHiddenAsync(InstagramAccount account, string accessToken, string igCommentId, bool hide, CancellationToken ct) =>
        Delay(ct);

    public Task DeleteCommentAsync(InstagramAccount account, string accessToken, string igCommentId, CancellationToken ct) =>
        Delay(ct);

    public Task DeleteMediaAsync(InstagramAccount account, string accessToken, string igMediaId, CancellationToken ct) =>
        Delay(ct);

    public async Task<TokenExchangeResult> RefreshLongLivedTokenAsync(InstagramAccount account, string accessToken, string? appId, string? appSecret, CancellationToken ct)
    {
        await Delay(ct).ConfigureAwait(false);
        return new TokenExchangeResult
        {
            AccessToken = $"DEMO_TOKEN_{account.Username}_{DateTimeOffset.UtcNow:yyyyMMdd}",
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(60)
        };
    }

    private async Task Delay(CancellationToken ct)
    {
        if (_stepDelay > TimeSpan.Zero)
            await Task.Delay(_stepDelay, ct).ConfigureAwait(false);
    }
}
