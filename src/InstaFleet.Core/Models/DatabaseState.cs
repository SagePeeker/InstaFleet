namespace InstaFleet.Core.Models;

public sealed class DatabaseState
{
    public int SchemaVersion { get; set; } = 2;
    public string LastAppVersion { get; set; } = string.Empty;
    public DateTimeOffset LastSavedAt { get; set; } = DateTimeOffset.UtcNow;
    public AppSettings Settings { get; set; } = new();
    public List<InstagramAccount> Accounts { get; set; } = [];
    public List<string> DeletedAccountIds { get; set; } = [];
    public List<MediaPostRecord> MediaPosts { get; set; } = [];
    public List<CommentRecord> Comments { get; set; } = [];
    public List<PublishCampaign> Campaigns { get; set; } = [];
    public List<AuditEntry> AuditLogs { get; set; } = [];
}
