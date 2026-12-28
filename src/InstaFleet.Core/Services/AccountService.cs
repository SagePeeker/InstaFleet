using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class FleetKpiSnapshot
{
    public int TotalAccounts { get; init; }
    public int LiveAccounts { get; init; }
    public int DemoAccounts { get; init; }
    public int HealthyAccounts { get; init; }
    public int AttentionAccounts { get; init; }
    public long TotalFollowers { get; init; }
    public long TotalViews { get; init; }
    public long TotalReach { get; init; }
    public long TotalInteractions { get; init; }
    public double AvgEngagementRate { get; init; }
    public int UnrepliedComments { get; init; }
    public int QuotaUsedTotal { get; init; }
    public int QuotaCapacityTotal { get; init; }
    public int ActivePublishJobs { get; init; }
    public int PublishedJobs { get; init; }
    public int FailedJobs { get; init; }
    public int PendingJobs { get; init; }
    public int SkippedJobs { get; init; }
    public List<DailyMetricPoint> DailyTrend { get; init; } = [];
}

public sealed class AccountService
{
    private readonly IInstagramGateway _gateway;
    private readonly ISecretProtector _protector;
    private readonly Func<AppSettings> _settingsProvider;

    public AccountService(
        IInstagramGateway gateway,
        ISecretProtector protector,
        Func<AppSettings> settingsProvider)
    {
        _gateway = gateway;
        _protector = protector;
        _settingsProvider = settingsProvider;
    }

    public static AccountHealth EvaluateHealth(InstagramAccount account)
    {
        if (account.Mode == AccountMode.Live && string.IsNullOrWhiteSpace(account.EncryptedAccessToken))
            return AccountHealth.NeedsReauth;

        if (account.TokenExpiresAt.HasValue)
        {
            var days = (account.TokenExpiresAt.Value - DateTimeOffset.UtcNow).TotalDays;
            if (days < 0) return AccountHealth.NeedsReauth;
            if (days <= 14) return AccountHealth.TokenExpiring;
        }

        if (account.QuotaTotal > 0 && (double)account.QuotaUsed / account.QuotaTotal >= 0.90)
            return AccountHealth.RateLimited;

        if (account.AppUsagePercent >= 85)
            return AccountHealth.RateLimited;

        return account.LastSyncedAt.HasValue ? AccountHealth.Healthy : AccountHealth.Unknown;
    }

    public async Task<string> TestAccountAsync(InstagramAccount account, CancellationToken ct)
    {
        var token = account.Mode == AccountMode.Live ? _protector.Unprotect(account.EncryptedAccessToken) : string.Empty;
        return await _gateway.TestConnectionAsync(account, token, ct).ConfigureAwait(false);
    }

    public async Task<(bool Ok, string Message, AccountSyncResult? Result)> SyncAccountAsync(
        InstagramAccount account,
        List<MediaPostRecord> allPosts,
        List<CommentRecord> allComments,
        CancellationToken ct,
        object? listSyncRoot = null)
    {
        var token = string.Empty;
        if (account.Mode == AccountMode.Live)
        {
            try { token = _protector.Unprotect(account.EncryptedAccessToken); }
            catch (Exception ex)
            {
                account.Health = AccountHealth.NeedsReauth;
                account.LastError = ex.Message;
                return (false, ex.Message, null);
            }
        }

        try
        {
            var res = await _gateway.SyncAccountAsync(account, token, 10, ct).ConfigureAwait(false);
            account.IgUserId = string.IsNullOrWhiteSpace(res.IgUserId) ? account.IgUserId : res.IgUserId;
            if (!string.IsNullOrWhiteSpace(res.Username)) account.Username = res.Username;
            if (!string.IsNullOrWhiteSpace(res.DisplayName)) account.DisplayName = res.DisplayName;
            account.Biography = res.Biography;
            account.Website = res.Website;
            account.ProfilePictureUrl = res.ProfilePictureUrl;
            account.FollowersCount = res.FollowersCount;
            account.FollowsCount = res.FollowsCount;
            account.MediaCount = res.MediaCount;
            account.QuotaUsed = res.QuotaUsed;
            account.QuotaTotal = res.QuotaTotal > 0 ? res.QuotaTotal : account.QuotaTotal;
            account.AppUsagePercent = res.AppUsagePercent;
            account.LastSyncedAt = DateTimeOffset.UtcNow;
            account.LastError = string.Empty;

            List<MediaPostRecord> accountPosts;
            int unrepliedCount;
            if (listSyncRoot is not null)
            {
                lock (listSyncRoot)
                {
                    MergePostsAndComments(account, res, allPosts, allComments, out accountPosts, out unrepliedCount);
                }
            }
            else
            {
                MergePostsAndComments(account, res, allPosts, allComments, out accountPosts, out unrepliedCount);
            }

            if (account.Mode == AccountMode.Live && accountPosts.Count > 0)
            {
                account.TotalViews = accountPosts.Sum(p => p.Views);
                account.TotalReach = accountPosts.Sum(p => p.Reach);
                account.TotalLikes = accountPosts.Sum(p => p.Likes);
                account.TotalComments = accountPosts.Sum(p => p.CommentsCount);
                account.TotalShares = accountPosts.Sum(p => p.Shares);
                account.TotalSaves = accountPosts.Sum(p => p.Saves);
                account.AvgEngagementRate = account.TotalReach > 0
                    ? Math.Round((double)account.TotalInteractions / account.TotalReach * 100.0, 2)
                    : 0;
            }
            else if (account.Mode == AccountMode.Demo && res.RecentMedia.Count > 0)
            {
                var latest = res.RecentMedia[0];
                account.TotalViews += latest.Views;
                account.TotalReach += latest.Reach;
                account.TotalLikes += latest.Likes;
                account.TotalComments += latest.CommentsCount;
                account.TotalShares += latest.Shares;
                account.TotalSaves += latest.Saves;
                account.AvgEngagementRate = account.TotalReach > 0
                    ? Math.Round((double)account.TotalInteractions / account.TotalReach * 100.0, 2)
                    : 0;

                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var pt = account.MetricsHistory.FirstOrDefault(h => h.Date == today);
                if (pt is null)
                {
                    account.MetricsHistory.Add(new DailyMetricPoint { Date = today, Views = latest.Views, Reach = latest.Reach, Likes = latest.Likes, Comments = latest.CommentsCount });
                }
                else
                {
                    pt.Views += latest.Views;
                    pt.Reach += latest.Reach;
                    pt.Likes += latest.Likes;
                    pt.Comments += latest.CommentsCount;
                }
            }

            account.UnrepliedCommentsCount = unrepliedCount;
            account.Health = EvaluateHealth(account);
            return (true, $"Synced {account.Handle} ({account.FollowersCount:N0} followers, quota {account.QuotaDisplay}).", res);
        }
        catch (GatewayException ex)
        {
            var safe = WindowsDpapiSecretProtector.Redact(ex.Message, token);
            account.LastError = safe;
            account.Health = ex.ErrorKind switch
            {
                MetaErrorKind.TokenExpired => AccountHealth.NeedsReauth,
                MetaErrorKind.RateLimit or MetaErrorKind.QuotaExceeded => AccountHealth.RateLimited,
                _ => AccountHealth.Error
            };
            return (false, safe, null);
        }
        catch (Exception ex)
        {
            var safe = WindowsDpapiSecretProtector.Redact(ex.Message, token);
            account.LastError = safe;
            account.Health = AccountHealth.Error;
            return (false, safe, null);
        }
    }

    private static void MergePostsAndComments(
        InstagramAccount account,
        AccountSyncResult res,
        List<MediaPostRecord> allPosts,
        List<CommentRecord> allComments,
        out List<MediaPostRecord> accountPosts,
        out int unrepliedCount)
    {
        // Merge posts by (accountId, igMediaId) cleanly without duplicates.
        foreach (var post in res.RecentMedia)
        {
            var existing = allPosts.FirstOrDefault(p => p.AccountId == account.Id && p.IgMediaId == post.IgMediaId);
            if (existing is null)
            {
                allPosts.Add(post);
            }
            else
            {
                existing.Views = post.Views;
                existing.Reach = post.Reach;
                existing.Likes = post.Likes;
                existing.CommentsCount = post.CommentsCount;
                existing.Shares = post.Shares;
                existing.Saves = post.Saves;
                existing.TotalInteractions = post.TotalInteractions;
                existing.ReelsSkipRate = post.ReelsSkipRate;
                existing.EngagementRate = post.EngagementRate;
                existing.FetchedAt = post.FetchedAt;
            }
        }

        foreach (var c in res.Comments)
        {
            var existing = allComments.FirstOrDefault(x => x.AccountId == account.Id && x.IgCommentId == c.IgCommentId);
            if (existing is null)
            {
                allComments.Add(c);
            }
            else
            {
                existing.IsHidden = c.IsHidden;
                existing.LikeCount = c.LikeCount;
                existing.HasOwnerReply = c.HasOwnerReply;
                existing.Replies = c.Replies;
            }
        }

        accountPosts = allPosts.Where(p => p.AccountId == account.Id).ToList();
        unrepliedCount = allComments.Count(c => c.AccountId == account.Id && !c.HasOwnerReply && !c.IsHidden && !c.IsDeleted);
    }

    public async Task<(bool Ok, string Message)> RefreshTokenAsync(InstagramAccount account, CancellationToken ct)
    {
        var settings = _settingsProvider();
        var token = account.Mode == AccountMode.Live ? _protector.Unprotect(account.EncryptedAccessToken) : string.Empty;
        string? secret = null;
        if (account.Mode == AccountMode.Live && !string.IsNullOrEmpty(settings.EncryptedMetaAppSecret))
        {
            try { secret = _protector.Unprotect(settings.EncryptedMetaAppSecret); } catch { }
        }

        try
        {
            var refreshed = await _gateway.RefreshLongLivedTokenAsync(account, token, settings.MetaAppId, secret, ct).ConfigureAwait(false);
            account.EncryptedAccessToken = account.Mode == AccountMode.Demo
                ? $"demo:{refreshed.AccessToken}"
                : _protector.Protect(refreshed.AccessToken);
            account.TokenExpiresAt = refreshed.ExpiresAt;
            account.LastError = string.Empty;
            account.Health = EvaluateHealth(account);
            return (true, $"Token refreshed for {account.Handle} (expires {account.TokenExpiresAt:yyyy-MM-dd}).");
        }
        catch (Exception ex)
        {
            var safe = WindowsDpapiSecretProtector.Redact(ex.Message, secret ?? token);
            account.LastError = safe;
            return (false, safe);
        }
    }

    public static FleetKpiSnapshot ComputeKpis(
        IReadOnlyCollection<InstagramAccount> accounts,
        IReadOnlyCollection<CommentRecord> comments,
        IReadOnlyCollection<PublishCampaign> campaigns)
    {
        var totalFollowers = accounts.Sum(a => a.FollowersCount);
        var totalViews = accounts.Sum(a => a.TotalViews);
        var totalReach = accounts.Sum(a => a.TotalReach);
        var totalInteractions = accounts.Sum(a => a.TotalInteractions);
        var avgEng = totalReach > 0 ? Math.Round((double)totalInteractions / totalReach * 100.0, 2) : 0;

        var dailyMap = new SortedDictionary<DateOnly, DailyMetricPoint>();
        foreach (var acc in accounts)
        {
            foreach (var p in acc.MetricsHistory)
            {
                if (!dailyMap.TryGetValue(p.Date, out var agg))
                {
                    agg = new DailyMetricPoint { Date = p.Date };
                    dailyMap[p.Date] = agg;
                }
                agg.Views += p.Views;
                agg.Reach += p.Reach;
                agg.Likes += p.Likes;
                agg.Comments += p.Comments;
                agg.Shares += p.Shares;
                agg.Saves += p.Saves;
                agg.PostsPublished += p.PostsPublished;
            }
        }

        var trend = dailyMap.Values.TakeLast(14).ToList();
        var allJobs = campaigns.SelectMany(c => c.Jobs).ToList();

        return new FleetKpiSnapshot
        {
            TotalAccounts = accounts.Count,
            LiveAccounts = accounts.Count(a => a.Mode == AccountMode.Live),
            DemoAccounts = accounts.Count(a => a.Mode == AccountMode.Demo),
            HealthyAccounts = accounts.Count(a => a.Health == AccountHealth.Healthy),
            AttentionAccounts = accounts.Count(a => a.Health is AccountHealth.TokenExpiring or AccountHealth.RateLimited or AccountHealth.Error or AccountHealth.NeedsReauth),
            TotalFollowers = totalFollowers,
            TotalViews = totalViews,
            TotalReach = totalReach,
            TotalInteractions = totalInteractions,
            AvgEngagementRate = avgEng,
            UnrepliedComments = comments.Count(c => !c.HasOwnerReply && !c.IsHidden && !c.IsDeleted),
            QuotaUsedTotal = accounts.Sum(a => a.QuotaUsed),
            QuotaCapacityTotal = accounts.Sum(a => Math.Max(0, a.QuotaTotal)),
            ActivePublishJobs = allJobs.Count(j => j.IsActive),
            PublishedJobs = allJobs.Count(j => j.Status == JobStatus.Published),
            FailedJobs = allJobs.Count(j => j.Status == JobStatus.Failed),
            PendingJobs = allJobs.Count(j => j.Status == JobStatus.Pending),
            SkippedJobs = allJobs.Count(j => j.Status == JobStatus.Skipped),
            DailyTrend = trend
        };
    }
}
