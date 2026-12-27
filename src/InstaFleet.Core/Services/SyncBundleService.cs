using System.Text.Json;
using System.Text.Json.Serialization;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class SyncDailyMetricDto
{
    public string Date { get; set; } = string.Empty; // yyyy-MM-dd
    public long Views { get; set; }
    public long Reach { get; set; }
    public long Likes { get; set; }
    public long Comments { get; set; }
    public long Shares { get; set; }
    public long Saves { get; set; }
    public int PostsPublished { get; set; }
}

public sealed class SyncAccountDto
{
    public string Id { get; set; } = string.Empty;
    public string IgUserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Group { get; set; } = "Brands";
    public string Tags { get; set; } = string.Empty;
    public string AuthProvider { get; set; } = "FB_BUSINESS"; // FB_BUSINESS | IG_LOGIN
    public string? AccessToken { get; set; } // ONLY inside AES-256-GCM encrypted envelope when user opts in
    public long? TokenExpiresAtMs { get; set; }
    public long Followers { get; set; }
    public long Follows { get; set; }
    public long MediaCount { get; set; }
    public string Biography { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string Health { get; set; } = "Unknown";
    public string LastError { get; set; } = string.Empty;
    public long? LastSyncedAtMs { get; set; }
    public long? LastPostedAtMs { get; set; }
    public string LastPostStatus { get; set; } = "—";
    public int QuotaUsed { get; set; }
    public int QuotaTotal { get; set; } = 100;
    public long TotalViews { get; set; }
    public long TotalReach { get; set; }
    public long TotalLikes { get; set; }
    public long TotalComments { get; set; }
    public long TotalShares { get; set; }
    public long TotalSaves { get; set; }
    public double AvgEngagementRate { get; set; }
    public string Notes { get; set; } = string.Empty;
    public long UpdatedAtMs { get; set; }

    public string BioDraft { get; set; } = string.Empty;
    public string TitleDraft { get; set; } = string.Empty;
    public string MentionsDraft { get; set; } = string.Empty;
    public string HashtagsDraft { get; set; } = string.Empty;
    public string PollQuestion { get; set; } = string.Empty;
    public string PollOptionA { get; set; } = string.Empty;
    public string PollOptionB { get; set; } = string.Empty;
    public long DraftUpdatedAtMs { get; set; }

    public string OverlayMode { get; set; } = "NONE"; // NONE | FRAMED_BORDER | FLOAT_OVER_VIDEO | GLOBAL
    public string OverlayHeading { get; set; } = string.Empty;
    public string OverlayFollowCta { get; set; } = "Follow {handle}";
    public string OverlayAccentHex { get; set; } = "#E1306C";
    public string OverlayFrameBgHex { get; set; } = "#0D1117";

    public List<SyncDailyMetricDto> DailyMetrics { get; set; } = [];
}

public sealed class SyncMediaPostDto
{
    public string AccountIgUserId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string AccountGroup { get; set; } = string.Empty;
    public string IgMediaId { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public string MediaProductType { get; set; } = "REELS";
    public string Permalink { get; set; } = string.Empty;
    public long TimestampMs { get; set; }
    public long Views { get; set; }
    public long Reach { get; set; }
    public long Likes { get; set; }
    public long CommentsCount { get; set; }
    public long Shares { get; set; }
    public long Saves { get; set; }
    public double? ReelsSkipRate { get; set; }
    public double EngagementRate { get; set; }
}

public sealed class SyncCommentDto
{
    public string AccountIgUserId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string IgCommentId { get; set; } = string.Empty;
    public string IgMediaId { get; set; } = string.Empty;
    public string AuthorUsername { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public long TimestampMs { get; set; }
    public bool IsHidden { get; set; }
    public bool IsDeleted { get; set; }
    public int LikeCount { get; set; }
    public bool HasOwnerReply { get; set; }
    public string LastActionStatus { get; set; } = string.Empty;
}

public sealed class SyncJobDto
{
    public string Id { get; set; } = string.Empty;
    public string CampaignId { get; set; } = string.Empty;
    public string CampaignName { get; set; } = string.Empty;
    public string AccountIgUserId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string MediaKind { get; set; } = "REELS";
    public string Caption { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public string ContainerId { get; set; } = string.Empty;
    public string PublishedMediaId { get; set; } = string.Empty;
    public string Permalink { get; set; } = string.Empty;
    public string ErrorMessage { get; set; } = string.Empty;
    public bool OverlayApplied { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class SyncSettingsDto
{
    public string GraphApiVersion { get; set; } = "v27.0";
    public int DefaultStaggerSeconds { get; set; } = 15;
    public int DefaultMaxConcurrency { get; set; } = 2;
    public int DefaultMaxRetries { get; set; } = 3;
}

public sealed class SyncBundle
{
    public int SchemaVersion { get; set; } = 2;
    public string DeviceName { get; set; } = Environment.MachineName;
    public long ExportedAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public SyncSettingsDto Settings { get; set; } = new();
    public List<SyncAccountDto> Accounts { get; set; } = [];
    public List<string> DeletedIgUserIds { get; set; } = [];
    public List<SyncMediaPostDto> MediaPosts { get; set; } = [];
    public List<SyncCommentDto> Comments { get; set; } = [];
    public List<SyncJobDto> Jobs { get; set; } = [];
}

public sealed class SyncMergeSummary
{
    public int AccountsAdded { get; set; }
    public int AccountsUpdated { get; set; }
    public int AccountsRemoved { get; set; }
    public int PostsMerged { get; set; }
    public int CommentsMerged { get; set; }
    public int JobsMerged { get; set; }
    public string ToDisplayString() =>
        $"Synced: +{AccountsAdded} / ~{AccountsUpdated} / -{AccountsRemoved} accounts, {PostsMerged} posts, {CommentsMerged} comments, {JobsMerged} jobs";
}

public static class SyncBundleService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string SerializeBundle(SyncBundle bundle) => JsonSerializer.Serialize(bundle, JsonOptions);
    public static SyncBundle DeserializeBundle(string json) =>
        JsonSerializer.Deserialize<SyncBundle>(json, JsonOptions)
        ?? throw new InvalidDataException("Empty sync bundle.");

    public static SyncBundle BuildBundle(DatabaseState state, ISecretProtector protector, bool includeTokens)
    {
        var bundle = new SyncBundle
        {
            SchemaVersion = 2,
            DeviceName = Environment.MachineName,
            ExportedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            DeletedIgUserIds = state.DeletedAccountIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Settings = new SyncSettingsDto
            {
                GraphApiVersion = state.Settings.GraphApiVersion,
                DefaultStaggerSeconds = state.Settings.DefaultStaggerSeconds,
                DefaultMaxConcurrency = state.Settings.DefaultMaxConcurrency,
                DefaultMaxRetries = state.Settings.DefaultMaxRetries
            }
        };

        var accById = state.Accounts.ToDictionary(a => a.Id, StringComparer.Ordinal);
        foreach (var a in state.Accounts.Where(x => x.Mode == AccountMode.Live))
        {
            string? plainTok = null;
            if (includeTokens && !string.IsNullOrEmpty(a.EncryptedAccessToken))
            {
                try { plainTok = protector.Unprotect(a.EncryptedAccessToken); } catch { }
            }

            var ovMode = a.OverlayOverride is null
                ? "GLOBAL"
                : (!a.OverlayOverride.Enabled
                    ? "NONE"
                    : (a.OverlayOverride.LayoutMode == OverlayLayoutMode.FloatOverVideo ? "FLOAT_OVER_VIDEO" : "FRAMED_BORDER"));

            bundle.Accounts.Add(new SyncAccountDto
            {
                Id = a.Id,
                IgUserId = a.IgUserId,
                Username = a.Username,
                DisplayName = a.DisplayName,
                Group = a.Group,
                Tags = a.Tags,
                AuthProvider = a.AuthProvider == AuthProvider.InstagramLoginGraph ? "IG_LOGIN" : "FB_BUSINESS",
                AccessToken = string.IsNullOrEmpty(plainTok) ? null : plainTok,
                TokenExpiresAtMs = a.TokenExpiresAt?.ToUnixTimeMilliseconds(),
                Followers = a.FollowersCount,
                Follows = a.FollowsCount,
                MediaCount = a.MediaCount,
                Biography = a.Biography,
                Website = a.Website,
                Health = a.Health.ToString(),
                LastError = a.LastError,
                LastSyncedAtMs = a.LastSyncedAt?.ToUnixTimeMilliseconds(),
                LastPostedAtMs = a.LastPostedAt?.ToUnixTimeMilliseconds(),
                LastPostStatus = a.LastPostStatus,
                QuotaUsed = a.QuotaUsed,
                QuotaTotal = a.QuotaTotal,
                TotalViews = a.TotalViews,
                TotalReach = a.TotalReach,
                TotalLikes = a.TotalLikes,
                TotalComments = a.TotalComments,
                TotalShares = a.TotalShares,
                TotalSaves = a.TotalSaves,
                AvgEngagementRate = a.AvgEngagementRate,
                Notes = a.Notes,
                UpdatedAtMs = a.UpdatedAt.ToUnixTimeMilliseconds(),
                BioDraft = a.Draft.BioDraft,
                TitleDraft = a.Draft.TitleDraft,
                MentionsDraft = a.Draft.DefaultMentions,
                HashtagsDraft = a.Draft.DefaultHashtags,
                PollQuestion = a.Draft.PollQuestionDraft,
                PollOptionA = a.Draft.PollOptionA,
                PollOptionB = a.Draft.PollOptionB,
                DraftUpdatedAtMs = a.Draft.UpdatedAt.ToUnixTimeMilliseconds(),
                OverlayMode = ovMode,
                OverlayHeading = a.OverlayOverride?.HeadingText ?? string.Empty,
                OverlayFollowCta = a.OverlayOverride?.FollowCtaText ?? "Follow {handle}",
                OverlayAccentHex = a.OverlayOverride?.AccentColorHex ?? "#E1306C",
                OverlayFrameBgHex = a.OverlayOverride?.FrameBackgroundHex ?? "#0D1117",
                DailyMetrics = a.MetricsHistory.TakeLast(14).Select(m => new SyncDailyMetricDto
                {
                    Date = m.Date.ToString("yyyy-MM-dd"),
                    Views = m.Views,
                    Reach = m.Reach,
                    Likes = m.Likes,
                    Comments = m.Comments,
                    Shares = m.Shares,
                    Saves = m.Saves,
                    PostsPublished = m.PostsPublished
                }).ToList()
            });
        }

        foreach (var p in state.MediaPosts.Where(x => x.Mode == AccountMode.Live).OrderByDescending(x => x.Timestamp).Take(300))
        {
            if (!accById.TryGetValue(p.AccountId, out var acc)) continue;
            bundle.MediaPosts.Add(new SyncMediaPostDto
            {
                AccountIgUserId = acc.IgUserId,
                AccountUsername = p.AccountUsername,
                AccountGroup = p.AccountGroup,
                IgMediaId = p.IgMediaId,
                Caption = p.Caption,
                MediaProductType = p.MediaProductType,
                Permalink = p.Permalink,
                TimestampMs = p.Timestamp.ToUnixTimeMilliseconds(),
                Views = p.Views,
                Reach = p.Reach,
                Likes = p.Likes,
                CommentsCount = p.CommentsCount,
                Shares = p.Shares,
                Saves = p.Saves,
                ReelsSkipRate = p.ReelsSkipRate,
                EngagementRate = p.EngagementRate
            });
        }

        foreach (var c in state.Comments.Where(x => x.Mode == AccountMode.Live).OrderByDescending(x => x.Timestamp).Take(400))
        {
            if (!accById.TryGetValue(c.AccountId, out var acc)) continue;
            bundle.Comments.Add(new SyncCommentDto
            {
                AccountIgUserId = acc.IgUserId,
                AccountUsername = c.AccountUsername,
                IgCommentId = c.IgCommentId,
                IgMediaId = c.IgMediaId,
                AuthorUsername = c.AuthorUsername,
                Text = c.Text,
                TimestampMs = c.Timestamp.ToUnixTimeMilliseconds(),
                IsHidden = c.IsHidden,
                IsDeleted = c.IsDeleted,
                LikeCount = c.LikeCount,
                HasOwnerReply = c.HasOwnerReply,
                LastActionStatus = c.LastActionStatus
            });
        }

        foreach (var camp in state.Campaigns.OrderByDescending(c => c.CreatedAt).Take(15))
        {
            foreach (var j in camp.Jobs.Where(x => x.AccountMode == AccountMode.Live).Take(200))
            {
                bundle.Jobs.Add(new SyncJobDto
                {
                    Id = j.Id,
                    CampaignId = camp.Id,
                    CampaignName = camp.Name,
                    AccountIgUserId = j.IgUserId,
                    AccountUsername = j.AccountUsername,
                    MediaKind = camp.MediaKind.ToString().ToUpperInvariant(),
                    Caption = j.ResolvedCaption,
                    Status = j.Status.ToString().ToUpperInvariant(),
                    ContainerId = j.ContainerId,
                    PublishedMediaId = j.PublishedMediaId,
                    Permalink = j.Permalink,
                    ErrorMessage = j.ErrorMessage,
                    OverlayApplied = j.OverlayApplied,
                    UpdatedAtMs = j.UpdatedAt.ToUnixTimeMilliseconds()
                });
            }
        }

        return bundle;
    }

    public static SyncMergeSummary MergeBundle(DatabaseState state, SyncBundle incoming, ISecretProtector protector)
    {
        var summary = new SyncMergeSummary();

        // 1. Honor deletion tombstones cleanly
        var incomingDeleted = new HashSet<string>(incoming.DeletedIgUserIds, StringComparer.OrdinalIgnoreCase);
        foreach (var del in incomingDeleted)
        {
            if (!state.DeletedAccountIds.Contains(del, StringComparer.OrdinalIgnoreCase))
                state.DeletedAccountIds.Add(del);
            var removed = state.Accounts.RemoveAll(a => string.Equals(a.IgUserId, del, StringComparison.OrdinalIgnoreCase));
            summary.AccountsRemoved += removed;
        }
        var allDeleted = new HashSet<string>(state.DeletedAccountIds, StringComparer.OrdinalIgnoreCase);

        // 2. Merge settings (preserve non-empty Graph API version)
        if (!string.IsNullOrWhiteSpace(incoming.Settings.GraphApiVersion))
            state.Settings.GraphApiVersion = incoming.Settings.GraphApiVersion.Trim();

        // 3. Merge accounts by IgUserId (Last-Write-Wins for profile/metrics & separately for drafts!)
        foreach (var dto in incoming.Accounts)
        {
            if (string.IsNullOrWhiteSpace(dto.IgUserId) || allDeleted.Contains(dto.IgUserId))
                continue;

            var existing = state.Accounts.FirstOrDefault(a => string.Equals(a.IgUserId, dto.IgUserId, StringComparison.OrdinalIgnoreCase));
            var incomingUpdated = DateTimeOffset.FromUnixTimeMilliseconds(dto.UpdatedAtMs > 0 ? dto.UpdatedAtMs : incoming.ExportedAtMs);
            var incomingDraftUpdated = DateTimeOffset.FromUnixTimeMilliseconds(dto.DraftUpdatedAtMs > 0 ? dto.DraftUpdatedAtMs : incoming.ExportedAtMs);

            if (existing is null)
            {
                var created = new InstagramAccount
                {
                    Id = string.IsNullOrWhiteSpace(dto.Id) ? Guid.NewGuid().ToString("N") : dto.Id,
                    IgUserId = dto.IgUserId,
                    Username = dto.Username,
                    DisplayName = dto.DisplayName,
                    Group = string.IsNullOrWhiteSpace(dto.Group) ? "Brands" : dto.Group,
                    Tags = dto.Tags,
                    Mode = AccountMode.Live,
                    AuthProvider = dto.AuthProvider == "IG_LOGIN" ? AuthProvider.InstagramLoginGraph : AuthProvider.FacebookBusinessGraph,
                    EncryptedAccessToken = !string.IsNullOrEmpty(dto.AccessToken) ? protector.Protect(dto.AccessToken) : string.Empty,
                    TokenExpiresAt = dto.TokenExpiresAtMs.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(dto.TokenExpiresAtMs.Value) : null,
                    FollowersCount = dto.Followers,
                    FollowsCount = dto.Follows,
                    MediaCount = dto.MediaCount,
                    Biography = dto.Biography,
                    Website = dto.Website,
                    Health = Enum.TryParse<AccountHealth>(dto.Health, true, out var h) ? h : AccountHealth.Unknown,
                    LastError = dto.LastError,
                    LastSyncedAt = dto.LastSyncedAtMs.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(dto.LastSyncedAtMs.Value) : null,
                    LastPostedAt = dto.LastPostedAtMs.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(dto.LastPostedAtMs.Value) : null,
                    LastPostStatus = dto.LastPostStatus,
                    QuotaUsed = dto.QuotaUsed,
                    QuotaTotal = dto.QuotaTotal > 0 ? dto.QuotaTotal : 100,
                    TotalViews = dto.TotalViews,
                    TotalReach = dto.TotalReach,
                    TotalLikes = dto.TotalLikes,
                    TotalComments = dto.TotalComments,
                    TotalShares = dto.TotalShares,
                    TotalSaves = dto.TotalSaves,
                    AvgEngagementRate = dto.AvgEngagementRate,
                    Notes = dto.Notes,
                    UpdatedAt = incomingUpdated,
                    Draft = new AccountDraftMeta
                    {
                        BioDraft = dto.BioDraft,
                        TitleDraft = dto.TitleDraft,
                        DefaultMentions = dto.MentionsDraft,
                        DefaultHashtags = dto.HashtagsDraft,
                        PollQuestionDraft = dto.PollQuestion,
                        PollOptionA = dto.PollOptionA,
                        PollOptionB = dto.PollOptionB,
                        UpdatedAt = incomingDraftUpdated
                    },
                    OverlayOverride = MapOverlayFromDto(dto),
                    MetricsHistory = MapDailyFromDto(dto.DailyMetrics)
                };
                state.Accounts.Add(created);
                summary.AccountsAdded++;
            }
            else
            {
                var changed = false;
                if (!string.IsNullOrEmpty(dto.AccessToken) && string.IsNullOrEmpty(existing.EncryptedAccessToken))
                {
                    existing.EncryptedAccessToken = protector.Protect(dto.AccessToken);
                    changed = true;
                }
                if (incomingUpdated > existing.UpdatedAt)
                {
                    existing.Username = string.IsNullOrWhiteSpace(dto.Username) ? existing.Username : dto.Username;
                    existing.DisplayName = dto.DisplayName;
                    existing.Group = string.IsNullOrWhiteSpace(dto.Group) ? existing.Group : dto.Group;
                    existing.Tags = dto.Tags;
                    existing.AuthProvider = dto.AuthProvider == "IG_LOGIN" ? AuthProvider.InstagramLoginGraph : AuthProvider.FacebookBusinessGraph;
                    if (!string.IsNullOrEmpty(dto.AccessToken))
                        existing.EncryptedAccessToken = protector.Protect(dto.AccessToken);
                    if (dto.TokenExpiresAtMs.HasValue)
                        existing.TokenExpiresAt = DateTimeOffset.FromUnixTimeMilliseconds(dto.TokenExpiresAtMs.Value);
                    existing.FollowersCount = Math.Max(existing.FollowersCount, dto.Followers);
                    existing.FollowsCount = dto.Follows > 0 ? dto.Follows : existing.FollowsCount;
                    existing.MediaCount = Math.Max(existing.MediaCount, dto.MediaCount);
                    existing.Biography = string.IsNullOrWhiteSpace(dto.Biography) ? existing.Biography : dto.Biography;
                    existing.Website = dto.Website;
                    existing.Health = Enum.TryParse<AccountHealth>(dto.Health, true, out var h) ? h : existing.Health;
                    existing.LastError = dto.LastError;
                    if (dto.LastSyncedAtMs.HasValue)
                        existing.LastSyncedAt = DateTimeOffset.FromUnixTimeMilliseconds(dto.LastSyncedAtMs.Value);
                    existing.QuotaUsed = dto.QuotaUsed;
                    existing.QuotaTotal = dto.QuotaTotal > 0 ? dto.QuotaTotal : existing.QuotaTotal;
                    existing.TotalViews = Math.Max(existing.TotalViews, dto.TotalViews);
                    existing.TotalReach = Math.Max(existing.TotalReach, dto.TotalReach);
                    existing.TotalLikes = Math.Max(existing.TotalLikes, dto.TotalLikes);
                    existing.TotalComments = Math.Max(existing.TotalComments, dto.TotalComments);
                    existing.TotalShares = Math.Max(existing.TotalShares, dto.TotalShares);
                    existing.TotalSaves = Math.Max(existing.TotalSaves, dto.TotalSaves);
                    existing.AvgEngagementRate = dto.AvgEngagementRate;
                    existing.Notes = dto.Notes;
                    existing.UpdatedAt = incomingUpdated;
                    if (dto.DailyMetrics.Count > 0) existing.MetricsHistory = MapDailyFromDto(dto.DailyMetrics);
                    changed = true;
                }
                if (incomingDraftUpdated > existing.Draft.UpdatedAt)
                {
                    existing.Draft = new AccountDraftMeta
                    {
                        BioDraft = dto.BioDraft,
                        TitleDraft = dto.TitleDraft,
                        DefaultMentions = dto.MentionsDraft,
                        DefaultHashtags = dto.HashtagsDraft,
                        PollQuestionDraft = dto.PollQuestion,
                        PollOptionA = dto.PollOptionA,
                        PollOptionB = dto.PollOptionB,
                        UpdatedAt = incomingDraftUpdated
                    };
                    if (!string.Equals(dto.OverlayMode, "GLOBAL", StringComparison.OrdinalIgnoreCase))
                        existing.OverlayOverride = MapOverlayFromDto(dto);
                    changed = true;
                }
                if (changed) summary.AccountsUpdated++;
            }
        }

        // 4. Merge media posts
        var accByIgId = state.Accounts.ToDictionary(a => a.IgUserId, StringComparer.OrdinalIgnoreCase);
        foreach (var pd in incoming.MediaPosts)
        {
            if (!accByIgId.TryGetValue(pd.AccountIgUserId, out var acc)) continue;
            var ex = state.MediaPosts.FirstOrDefault(p => p.AccountId == acc.Id && p.IgMediaId == pd.IgMediaId);
            if (ex is null)
            {
                state.MediaPosts.Add(new MediaPostRecord
                {
                    AccountId = acc.Id,
                    AccountUsername = pd.AccountUsername,
                    AccountGroup = pd.AccountGroup,
                    Mode = AccountMode.Live,
                    IgMediaId = pd.IgMediaId,
                    Caption = pd.Caption,
                    MediaProductType = pd.MediaProductType,
                    Permalink = pd.Permalink,
                    Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(pd.TimestampMs),
                    Views = pd.Views,
                    Reach = pd.Reach,
                    Likes = pd.Likes,
                    CommentsCount = pd.CommentsCount,
                    Shares = pd.Shares,
                    Saves = pd.Saves,
                    TotalInteractions = pd.Likes + pd.CommentsCount + pd.Shares + pd.Saves,
                    ReelsSkipRate = pd.ReelsSkipRate,
                    EngagementRate = pd.EngagementRate
                });
                summary.PostsMerged++;
            }
            else if (pd.Views >= ex.Views)
            {
                ex.Views = pd.Views;
                ex.Reach = pd.Reach;
                ex.Likes = pd.Likes;
                ex.CommentsCount = pd.CommentsCount;
                ex.Shares = pd.Shares;
                ex.Saves = pd.Saves;
                ex.ReelsSkipRate = pd.ReelsSkipRate;
                ex.EngagementRate = pd.EngagementRate;
            }
        }

        // 5. Merge comments
        foreach (var cd in incoming.Comments)
        {
            if (!accByIgId.TryGetValue(cd.AccountIgUserId, out var acc)) continue;
            var ex = state.Comments.FirstOrDefault(c => c.AccountId == acc.Id && c.IgCommentId == cd.IgCommentId);
            if (ex is null)
            {
                state.Comments.Add(new CommentRecord
                {
                    AccountId = acc.Id,
                    AccountUsername = cd.AccountUsername,
                    AccountGroup = acc.Group,
                    Mode = AccountMode.Live,
                    IgCommentId = cd.IgCommentId,
                    IgMediaId = cd.IgMediaId,
                    AuthorUsername = cd.AuthorUsername,
                    Text = cd.Text,
                    Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(cd.TimestampMs),
                    IsHidden = cd.IsHidden,
                    IsDeleted = cd.IsDeleted,
                    LikeCount = cd.LikeCount,
                    HasOwnerReply = cd.HasOwnerReply,
                    LastActionStatus = cd.LastActionStatus
                });
                summary.CommentsMerged++;
            }
            else
            {
                if (cd.IsDeleted) ex.IsDeleted = true;
                if (cd.HasOwnerReply) ex.HasOwnerReply = true;
                ex.IsHidden = cd.IsHidden || ex.IsHidden;
                if (!string.IsNullOrEmpty(cd.LastActionStatus)) ex.LastActionStatus = cd.LastActionStatus;
            }
        }

        // 6. Merge campaigns/jobs (keeps Android-posted jobs visible inside Windows Job Monitor!)
        foreach (var jd in incoming.Jobs)
        {
            if (string.IsNullOrWhiteSpace(jd.CampaignId) || string.IsNullOrWhiteSpace(jd.Id)) continue;
            var camp = state.Campaigns.FirstOrDefault(c => c.Id == jd.CampaignId);
            if (camp is null)
            {
                camp = new PublishCampaign
                {
                    Id = jd.CampaignId,
                    Name = string.IsNullOrWhiteSpace(jd.CampaignName) ? "Synced Mobile Campaign" : jd.CampaignName,
                    Status = CampaignStatus.Completed,
                    MediaKind = Enum.TryParse<MediaKind>(jd.MediaKind, true, out var mk) ? mk : MediaKind.Reels
                };
                state.Campaigns.Insert(0, camp);
            }
            var exJob = camp.Jobs.FirstOrDefault(j => j.Id == jd.Id);
            var jUpdated = DateTimeOffset.FromUnixTimeMilliseconds(jd.UpdatedAtMs > 0 ? jd.UpdatedAtMs : incoming.ExportedAtMs);
            if (exJob is null)
            {
                var accId = accByIgId.TryGetValue(jd.AccountIgUserId, out var a) ? a.Id : string.Empty;
                camp.Jobs.Add(new PublishJob
                {
                    Id = jd.Id,
                    CampaignId = camp.Id,
                    AccountId = accId,
                    IgUserId = jd.AccountIgUserId,
                    AccountUsername = jd.AccountUsername,
                    AccountMode = AccountMode.Live,
                    ResolvedCaption = jd.Caption,
                    Status = ParseJobStatus(jd.Status),
                    ProgressPercent = jd.Status.Equals("PUBLISHED", StringComparison.OrdinalIgnoreCase) ? 100 : 0,
                    ContainerId = jd.ContainerId,
                    PublishedMediaId = jd.PublishedMediaId,
                    Permalink = jd.Permalink,
                    ErrorMessage = jd.ErrorMessage,
                    OverlayApplied = jd.OverlayApplied,
                    UpdatedAt = jUpdated
                });
                summary.JobsMerged++;
            }
            else if (jUpdated > exJob.UpdatedAt && exJob.Status != JobStatus.Published)
            {
                exJob.Status = ParseJobStatus(jd.Status);
                exJob.ContainerId = jd.ContainerId;
                exJob.PublishedMediaId = jd.PublishedMediaId;
                exJob.Permalink = jd.Permalink;
                exJob.ErrorMessage = jd.ErrorMessage;
                exJob.UpdatedAt = jUpdated;
                summary.JobsMerged++;
            }
        }

        // Refresh campaign aggregate status after merging jobs
        foreach (var camp in state.Campaigns)
        {
            if (camp.Jobs.Count > 0 && camp.Jobs.All(j => j.IsTerminal))
                camp.Status = camp.FailedCount > 0 ? CampaignStatus.CompletedWithErrors : CampaignStatus.Completed;
        }

        return summary;
    }

    private static JobStatus ParseJobStatus(string raw) => raw.ToUpperInvariant() switch
    {
        "PUBLISHED" => JobStatus.Published,
        "FAILED" => JobStatus.Failed,
        "SKIPPED" => JobStatus.Skipped,
        "CANCELLED" => JobStatus.Cancelled,
        "PROCESSING" => JobStatus.Processing,
        "PUBLISHING" => JobStatus.Publishing,
        "INIT" or "INITIALIZING" => JobStatus.Initializing,
        "QUOTA" or "QUOTACHECK" => JobStatus.QuotaCheck,
        _ => JobStatus.Pending
    };

    private static OverlayConfig? MapOverlayFromDto(SyncAccountDto dto)
    {
        if (string.Equals(dto.OverlayMode, "GLOBAL", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(dto.OverlayMode, "NONE", StringComparison.OrdinalIgnoreCase))
            return new OverlayConfig { Enabled = false };
        return new OverlayConfig
        {
            Enabled = true,
            LayoutMode = string.Equals(dto.OverlayMode, "FLOAT_OVER_VIDEO", StringComparison.OrdinalIgnoreCase)
                ? OverlayLayoutMode.FloatOverVideo
                : OverlayLayoutMode.FramedBorder,
            HeadingText = dto.OverlayHeading,
            FollowCtaText = dto.OverlayFollowCta,
            AccentColorHex = OverlayConfigResolver.NormalizeHex(dto.OverlayAccentHex, "#E1306C", false),
            FrameBackgroundHex = OverlayConfigResolver.NormalizeHex(dto.OverlayFrameBgHex, "#0D1117", false)
        };
    }

    private static List<DailyMetricPoint> MapDailyFromDto(List<SyncDailyMetricDto> list)
    {
        var result = new List<DailyMetricPoint>();
        foreach (var m in list)
        {
            if (!DateOnly.TryParse(m.Date, out var d)) continue;
            result.Add(new DailyMetricPoint
            {
                Date = d,
                Views = m.Views,
                Reach = m.Reach,
                Likes = m.Likes,
                Comments = m.Comments,
                Shares = m.Shares,
                Saves = m.Saves,
                PostsPublished = m.PostsPublished
            });
        }
        return result;
    }
}
