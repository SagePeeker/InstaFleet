using System.Text.Json.Serialization;

namespace InstaFleet.Core.Models;

public sealed class DailyMetricPoint
{
    public DateOnly Date { get; set; }
    public long Views { get; set; }
    public long Reach { get; set; }
    public long Likes { get; set; }
    public long Comments { get; set; }
    public long Shares { get; set; }
    public long Saves { get; set; }
    public int PostsPublished { get; set; }
}

public sealed class InstagramAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string IgUserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Group { get; set; } = "Default";
    public string Tags { get; set; } = string.Empty;
    public AccountMode Mode { get; set; } = AccountMode.Live;
    public AuthProvider AuthProvider { get; set; } = AuthProvider.FacebookBusinessGraph;

    /// <summary>
    /// DPAPI-encrypted access token (prefixed with "dpapi:") or test placeholder in Demo mode.
    /// Never stored as plaintext in Live mode.
    /// </summary>
    public string EncryptedAccessToken { get; set; } = string.Empty;

    public DateTimeOffset? TokenExpiresAt { get; set; }
    public long FollowersCount { get; set; }
    public long FollowsCount { get; set; }
    public long MediaCount { get; set; }
    public string Biography { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string ProfilePictureUrl { get; set; } = string.Empty;

    public AccountHealth Health { get; set; } = AccountHealth.Unknown;
    public string LastError { get; set; } = string.Empty;
    public DateTimeOffset? LastSyncedAt { get; set; }
    public DateTimeOffset? LastPostedAt { get; set; }
    public string LastPostStatus { get; set; } = "—";

    public int QuotaUsed { get; set; }
    public int QuotaTotal { get; set; } = 100;
    public int AppUsagePercent { get; set; }

    public long TotalViews { get; set; }
    public long TotalReach { get; set; }
    public long TotalLikes { get; set; }
    public long TotalComments { get; set; }
    public long TotalShares { get; set; }
    public long TotalSaves { get; set; }
    public double AvgEngagementRate { get; set; }
    public int UnrepliedCommentsCount { get; set; }

    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public AccountDraftMeta Draft { get; set; } = new();
    public OverlayConfig? OverlayOverride { get; set; }
    public List<DailyMetricPoint> MetricsHistory { get; set; } = [];

    [JsonIgnore]
    public bool HasOverlayOverride => OverlayOverride is not null;

    [JsonIgnore]
    public string OverlayBadgeText => OverlayOverride is null
        ? "Global"
        : (OverlayOverride.Enabled ? "Custom" : "Off");

    [JsonIgnore]
    public bool IsSelected { get; set; }

    [JsonIgnore]
    public string Handle => Username.StartsWith('@') ? Username : $"@{Username}";

    [JsonIgnore]
    public string QuotaDisplay => $"{QuotaUsed} / {QuotaTotal}";

    [JsonIgnore]
    public double QuotaPercent => QuotaTotal > 0 ? Math.Clamp((double)QuotaUsed / QuotaTotal * 100.0, 0, 100) : 0;

    [JsonIgnore]
    public int? TokenDaysRemaining => TokenExpiresAt.HasValue
        ? (int)Math.Floor((TokenExpiresAt.Value - DateTimeOffset.UtcNow).TotalDays)
        : null;

    [JsonIgnore]
    public string TokenStatusDisplay
    {
        get
        {
            if (Mode == AccountMode.Demo) return "Demo Token";
            if (!TokenExpiresAt.HasValue) return "Unknown";
            var days = TokenDaysRemaining!.Value;
            if (days < 0) return "Expired";
            if (days == 0) return "< 1 day";
            return $"{days}d left";
        }
    }

    [JsonIgnore]
    public long TotalInteractions => TotalLikes + TotalComments + TotalShares + TotalSaves;
}
