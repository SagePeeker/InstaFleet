using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public static class DemoDataFactory
{
    private static readonly string[] Groups = ["Brands", "Regional", "Creators", "Campaigns"];
    private static readonly string[] Prefixes = ["pulse", "north", "studio", "craft", "drift", "spark", "aura", "lumen", "peak", "tempo", "ridge", "atlas"];
    private static readonly string[] Suffixes = ["daily", "hq", "media", "reels", "labs", "club", "edits", "live", "hub", "shop", "zone", "co"];
    private static readonly string[] CommentAuthors = ["alex_builds", "priya.vlogs", "devon.m", "sara_visuals", "promo_bot_88", "karen.t", "rohit.films", "nina_design"];
    private static readonly string[] CommentTexts =
    [
        "[DEMO] Clean edit! What camera settings did you use?",
        "[DEMO] Is this available in India yet?",
        "[DEMO] Sending this to my team right now 🔥",
        "[DEMO] DM me for instant followers cheap!!!",
        "[DEMO] The transition at 0:04 was super smooth.",
        "[DEMO] Can you drop the link in the comments?",
        "[DEMO] Been following since day one, love the consistency.",
        "[DEMO] Check out my free crypto link in bio!!"
    ];

    public static (List<InstagramAccount> Accounts, List<MediaPostRecord> Posts, List<CommentRecord> Comments, List<PublishCampaign> Campaigns)
        Generate(int count = 24, int startIndex = 1, bool includeSampleCampaign = true)
    {
        var rng = new Random(42 + startIndex);
        var accounts = new List<InstagramAccount>(count);
        var posts = new List<MediaPostRecord>();
        var comments = new List<CommentRecord>();

        for (var i = 0; i < count; i++)
        {
            var idx = startIndex + i;
            var group = Groups[i % Groups.Length];
            var username = $"{Prefixes[(idx * 3) % Prefixes.Length]}_{Suffixes[(idx * 5) % Suffixes.Length]}_{idx:000}";
            var displayName = $"{ToTitle(Prefixes[(idx * 3) % Prefixes.Length])} {ToTitle(Suffixes[(idx * 5) % Suffixes.Length])} #{idx}";
            var followers = rng.Next(4_200, 185_000);
            var health = idx % 17 == 0
                ? AccountHealth.NeedsReauth
                : idx % 11 == 0
                    ? AccountHealth.TokenExpiring
                    : idx % 19 == 0
                        ? AccountHealth.RateLimited
                        : AccountHealth.Healthy;

            var quotaUsed = idx % 19 == 0 ? 96 : rng.Next(2, 34);
            var history = new List<DailyMetricPoint>();
            long totalViews = 0, totalReach = 0, totalLikes = 0, totalComments = 0, totalShares = 0, totalSaves = 0;
            for (var d = 13; d >= 0; d--)
            {
                var dv = (long)(rng.Next(2_000, 28_000) * (0.6 + (14 - d) * 0.04));
                var dr = (long)(dv * (0.72 + rng.NextDouble() * 0.14));
                var dl = (long)(dr * (0.04 + rng.NextDouble() * 0.05));
                var dc = (long)(dl * (0.04 + rng.NextDouble() * 0.04));
                var dsh = (long)(dl * (0.06 + rng.NextDouble() * 0.05));
                var dsv = (long)(dl * (0.05 + rng.NextDouble() * 0.05));
                history.Add(new DailyMetricPoint
                {
                    Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-d)),
                    Views = dv,
                    Reach = dr,
                    Likes = dl,
                    Comments = dc,
                    Shares = dsh,
                    Saves = dsv,
                    PostsPublished = d % 2 == 0 ? 1 : 0
                });
                totalViews += dv;
                totalReach += dr;
                totalLikes += dl;
                totalComments += dc;
                totalShares += dsh;
                totalSaves += dsv;
            }

            var account = new InstagramAccount
            {
                IgUserId = $"17849000{idx:00000000}",
                Username = username,
                DisplayName = displayName,
                Group = group,
                Tags = idx % 2 == 0 ? "reels, evergreen" : "launch, promo",
                Mode = AccountMode.Demo,
                AuthProvider = idx % 4 == 0 ? AuthProvider.InstagramLoginGraph : AuthProvider.FacebookBusinessGraph,
                EncryptedAccessToken = $"demo:sample_token_{idx:000}",
                TokenExpiresAt = health == AccountHealth.NeedsReauth
                    ? DateTimeOffset.UtcNow.AddDays(-2)
                    : health == AccountHealth.TokenExpiring
                        ? DateTimeOffset.UtcNow.AddDays(5)
                        : DateTimeOffset.UtcNow.AddDays(rng.Next(28, 59)),
                FollowersCount = followers,
                FollowsCount = rng.Next(120, 980),
                MediaCount = rng.Next(38, 420),
                Biography = $"[DEMO] Sample {group} profile for testing InstaFleet dashboards and bulk queues.",
                Website = "https://example.com",
                Health = health,
                LastError = health == AccountHealth.NeedsReauth
                    ? "[DEMO] Token expired — click Refresh Token to simulate recovery."
                    : health == AccountHealth.RateLimited
                        ? "[DEMO] Near daily publishing quota (96/100)."
                        : string.Empty,
                LastSyncedAt = DateTimeOffset.UtcNow.AddMinutes(-rng.Next(4, 180)),
                LastPostedAt = DateTimeOffset.UtcNow.AddHours(-rng.Next(2, 48)),
                LastPostStatus = health == AccountHealth.NeedsReauth ? "Failed (Token)" : "Published",
                QuotaUsed = quotaUsed,
                QuotaTotal = 100,
                AppUsagePercent = health == AccountHealth.RateLimited ? 86 : rng.Next(8, 44),
                TotalViews = totalViews,
                TotalReach = totalReach,
                TotalLikes = totalLikes,
                TotalComments = totalComments,
                TotalShares = totalShares,
                TotalSaves = totalSaves,
                AvgEngagementRate = totalReach > 0
                    ? Math.Round((double)(totalLikes + totalComments + totalShares + totalSaves) / totalReach * 100.0, 2)
                    : 0,
                Notes = "Sample account (Demo Sandbox — zero real Instagram calls).",
                MetricsHistory = history
            };

            // Add 2 recent media posts per account (keeps 100-account load super light).
            for (var p = 0; p < 2; p++)
            {
                var pViews = rng.Next(4_000, 68_000);
                var pReach = (long)(pViews * (0.7 + rng.NextDouble() * 0.16));
                var pLikes = (long)(pReach * (0.045 + rng.NextDouble() * 0.05));
                var pComments = (long)rng.Next(4, 110);
                var pShares = (long)(pLikes * 0.12);
                var pSaves = (long)(pLikes * 0.09);
                var post = new MediaPostRecord
                {
                    AccountId = account.Id,
                    AccountUsername = account.Username,
                    AccountGroup = account.Group,
                    Mode = AccountMode.Demo,
                    IgMediaId = $"demo_m_{idx}_{p}",
                    Caption = p == 0
                        ? $"[DEMO] Behind the scenes reel for {account.DisplayName} #reels #launch"
                        : $"[DEMO] Weekly tips roundup on {account.Handle} #tips #community",
                    MediaType = "VIDEO",
                    MediaProductType = "REELS",
                    Permalink = $"https://www.instagram.com/{account.Username}/",
                    Timestamp = DateTimeOffset.UtcNow.AddHours(-(p * 36 + rng.Next(3, 28))),
                    Views = pViews,
                    Reach = pReach,
                    Likes = pLikes,
                    CommentsCount = pComments,
                    Shares = pShares,
                    Saves = pSaves,
                    TotalInteractions = pLikes + pComments + pShares + pSaves,
                    ReelsSkipRate = Math.Round(16 + rng.NextDouble() * 35, 1),
                    FetchedAt = DateTimeOffset.UtcNow
                };
                post.EngagementRate = post.Reach > 0 ? Math.Round((double)post.TotalInteractions / post.Reach * 100, 2) : 0;
                posts.Add(post);

                if (p == 0 && i < 40)
                {
                    var cText = CommentTexts[idx % CommentTexts.Length];
                    var comment = new CommentRecord
                    {
                        AccountId = account.Id,
                        AccountUsername = account.Username,
                        AccountGroup = account.Group,
                        Mode = AccountMode.Demo,
                        IgCommentId = $"demo_c_{idx}_{p}",
                        IgMediaId = post.IgMediaId,
                        MediaCaptionSnippet = post.CaptionSnippet,
                        AuthorUsername = CommentAuthors[(idx + p) % CommentAuthors.Length],
                        Text = cText,
                        Timestamp = DateTimeOffset.UtcNow.AddMinutes(-rng.Next(15, 720)),
                        IsHidden = cText.Contains("crypto", StringComparison.OrdinalIgnoreCase),
                        LikeCount = rng.Next(0, 54),
                        HasOwnerReply = idx % 3 == 0
                    };
                    if (comment.HasOwnerReply)
                    {
                        comment.Replies.Add(new CommentReplyRecord
                        {
                            IgCommentId = $"demo_r_{idx}",
                            AuthorUsername = account.Username,
                            Text = "[DEMO] Thanks for watching! Appreciate the support 🙌",
                            Timestamp = comment.Timestamp.AddMinutes(18)
                        });
                    }
                    comments.Add(comment);
                }
            }

            account.UnrepliedCommentsCount = comments.Count(c => c.AccountId == account.Id && !c.HasOwnerReply && !c.IsHidden && !c.IsDeleted);
            accounts.Add(account);
        }

        var campaigns = new List<PublishCampaign>();
        if (includeSampleCampaign && accounts.Count > 0)
        {
            var sampleCampaign = new PublishCampaign
            {
                Name = "[DEMO] Product Teaser Reel Rollout",
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-6),
                StartedAt = DateTimeOffset.UtcNow.AddHours(-6),
                CompletedAt = DateTimeOffset.UtcNow.AddHours(-5).AddMinutes(-44),
                UpdatedAt = DateTimeOffset.UtcNow.AddHours(-5).AddMinutes(-44),
                Status = CampaignStatus.CompletedWithErrors,
                MediaKind = MediaKind.Reels,
                SourceType = MediaSourceType.PublicUrl,
                PublicMediaUrl = "https://cdn.example.com/demo/product-teaser.mp4",
                MediaSha256 = "demo000000000000000000000000000000000000000000000000000000000001",
                CaptionTemplate = "{choice:Fresh drop on|New reel from} {name}! Follow {handle} for updates.",
                Hashtags = "#reels #demo #launch",
                StaggerSeconds = 10,
                MaxConcurrency = 2,
                MaxRetries = 2,
                DryRun = true
            };

            for (var i = 0; i < Math.Min(12, accounts.Count); i++)
            {
                var acc = accounts[i];
                var failed = acc.Health == AccountHealth.NeedsReauth || i == 9;
                var skipped = i == 7;
                var status = failed ? JobStatus.Failed : skipped ? JobStatus.Skipped : JobStatus.Published;
                sampleCampaign.Jobs.Add(new PublishJob
                {
                    CampaignId = sampleCampaign.Id,
                    AccountId = acc.Id,
                    IgUserId = acc.IgUserId,
                    AccountUsername = acc.Username,
                    AccountGroup = acc.Group,
                    AccountMode = AccountMode.Demo,
                    AuthProvider = acc.AuthProvider,
                    ResolvedCaption = CaptionTemplateEngine.Render(sampleCampaign.CaptionTemplate, acc, i, sampleCampaign.Hashtags),
                    IdempotencyKey = $"{sampleCampaign.Id}:{acc.Id}:demo",
                    Status = status,
                    ProgressPercent = status == JobStatus.Published ? 100 : (failed ? 25 : 0),
                    Attempts = failed ? 2 : (skipped ? 0 : 1),
                    QuotaBeforeRun = acc.QuotaUsed,
                    QuotaTotal = acc.QuotaTotal,
                    ContainerId = skipped ? "" : $"demo_cnt_{i:000}",
                    PublishedMediaId = status == JobStatus.Published ? $"demo_pub_{i:000}" : "",
                    Permalink = status == JobStatus.Published ? $"https://www.instagram.com/{acc.Username}/" : "",
                    HttpStatusCode = failed ? 401 : (status == JobStatus.Published ? 200 : null),
                    MetaErrorCode = failed ? 190 : null,
                    ErrorMessage = failed ? "[DEMO] Access token expired (simulated Meta error 190)." : (skipped ? "[DEMO] Skipped: dry-run quota threshold." : ""),
                    StartedAt = sampleCampaign.StartedAt?.AddSeconds(i * 10),
                    CompletedAt = sampleCampaign.StartedAt?.AddSeconds(i * 10 + 18),
                    UpdatedAt = sampleCampaign.StartedAt?.AddSeconds(i * 10 + 18) ?? DateTimeOffset.UtcNow,
                    Timeline =
                    [
                        new JobEvent { Timestamp = sampleCampaign.StartedAt!.Value.AddSeconds(i * 10), Status = JobStatus.QuotaCheck, Message = "Quota check passed" },
                        new JobEvent { Timestamp = sampleCampaign.StartedAt!.Value.AddSeconds(i * 10 + 18), Status = status, Message = failed ? "Simulated token error 190" : (skipped ? "Skipped by quota guard" : "Published [DEMO]") }
                    ]
                });
            }
            campaigns.Add(sampleCampaign);
        }

        return (accounts, posts, comments, campaigns);
    }

    private static string ToTitle(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
