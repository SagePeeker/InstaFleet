namespace InstaFleet.Core.Models;

public sealed class MediaPostRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string AccountId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string AccountGroup { get; set; } = string.Empty;
    public AccountMode Mode { get; set; } = AccountMode.Live;

    public string IgMediaId { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public string MediaType { get; set; } = "VIDEO";
    public string MediaProductType { get; set; } = "REELS";
    public string Permalink { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    public long Views { get; set; }
    public long Reach { get; set; }
    public long Likes { get; set; }
    public long CommentsCount { get; set; }
    public long Shares { get; set; }
    public long Saves { get; set; }
    public long TotalInteractions { get; set; }
    public double? ReelsSkipRate { get; set; }
    public double EngagementRate { get; set; }
    public DateTimeOffset FetchedAt { get; set; } = DateTimeOffset.UtcNow;

    public string CaptionSnippet => string.IsNullOrWhiteSpace(Caption)
        ? "(no caption)"
        : Caption.Length > 72 ? Caption[..69] + "..." : Caption;
}
