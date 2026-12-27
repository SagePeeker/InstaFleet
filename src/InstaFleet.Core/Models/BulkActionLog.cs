namespace InstaFleet.Core.Models;

public sealed class AuditEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public AuditLevel Level { get; set; } = AuditLevel.Info;
    public string Category { get; set; } = "System";
    public string AccountUsername { get; set; } = string.Empty;
    public string CampaignId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
}
