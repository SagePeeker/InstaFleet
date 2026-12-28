using System.Text.Json.Serialization;

namespace InstaFleet.Core.Models;

public sealed class JobEvent
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public JobStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class PublishJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string CampaignId { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string IgUserId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string AccountGroup { get; set; } = string.Empty;
    public AccountMode AccountMode { get; set; } = AccountMode.Live;
    public AuthProvider AuthProvider { get; set; } = AuthProvider.FacebookBusinessGraph;

    public string ResolvedCaption { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public bool OverlayApplied { get; set; }
    public string OverlaySourceLabel { get; set; } = string.Empty;
    public string VariantSummary { get; set; } = string.Empty;
    public string RenderedOverlayPath { get; set; } = string.Empty;
    public string RenderedMediaPath { get; set; } = string.Empty;

    public JobStatus Status { get; set; } = JobStatus.Pending;
    public int ProgressPercent { get; set; }
    public int Attempts { get; set; }
    public int QuotaBeforeRun { get; set; }
    public int QuotaTotal { get; set; } = 100;

    public string ContainerId { get; set; } = string.Empty;
    public string UploadUri { get; set; } = string.Empty;
    public long UploadBytesSent { get; set; }
    public long UploadTotalBytes { get; set; }
    public string PublishedMediaId { get; set; } = string.Empty;
    public string Permalink { get; set; } = string.Empty;

    public int? HttpStatusCode { get; set; }
    public int? MetaErrorCode { get; set; }
    public int? MetaErrorSubcode { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? NextRetryAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<JobEvent> Timeline { get; set; } = [];

    [JsonIgnore]
    public List<JobEvent> TimelineSnapshot
    {
        get
        {
            lock (Timeline)
            {
                return [.. Timeline];
            }
        }
    }

    public void AddTimelineEvent(JobStatus status, string message)
    {
        lock (Timeline)
        {
            Timeline.Add(new JobEvent { Timestamp = DateTimeOffset.UtcNow, Status = status, Message = message });
        }
    }

    [JsonIgnore]
    public bool IsTerminal => Status is JobStatus.Published or JobStatus.Failed or JobStatus.Skipped or JobStatus.Cancelled;

    [JsonIgnore]
    public bool IsActive => Status is JobStatus.QuotaCheck or JobStatus.Initializing or JobStatus.Uploading or JobStatus.Processing or JobStatus.Publishing;

    [JsonIgnore]
    public string DurationDisplay
    {
        get
        {
            if (!StartedAt.HasValue) return "—";
            var end = CompletedAt ?? DateTimeOffset.UtcNow;
            var span = end - StartedAt.Value;
            if (span.TotalSeconds < 1) return "< 1s";
            if (span.TotalMinutes < 1) return $"{span.TotalSeconds:0.0}s";
            return $"{(int)span.TotalMinutes}m {span.Seconds:00}s";
        }
    }

    [JsonIgnore]
    public string ErrorCodeDisplay => MetaErrorCode.HasValue
        ? (MetaErrorSubcode.HasValue ? $"{MetaErrorCode}/{MetaErrorSubcode}" : $"{MetaErrorCode}")
        : (HttpStatusCode.HasValue ? $"HTTP {HttpStatusCode}" : "—");
}

public sealed class PublishCampaign
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;

    public MediaKind MediaKind { get; set; } = MediaKind.Reels;
    public MediaSourceType SourceType { get; set; } = MediaSourceType.LocalFile;
    public string LocalFilePath { get; set; } = string.Empty;
    public string PublicMediaUrl { get; set; } = string.Empty;
    public string MediaSha256 { get; set; } = string.Empty;
    public long MediaFileSizeBytes { get; set; }

    public string CaptionTemplate { get; set; } = string.Empty;
    public string Hashtags { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public int ThumbOffsetMs { get; set; }
    public bool ShareToFeed { get; set; } = true;

    public int StaggerSeconds { get; set; } = 15;
    public int StaggerMaxSeconds { get; set; }
    public int MaxConcurrency { get; set; } = 2;
    public int MaxRetries { get; set; } = 3;
    public bool RespectDailyQuota { get; set; } = true;
    public bool DryRun { get; set; }
    public OverlayConfig? GlobalOverlay { get; set; }
    public bool UseAccountOverlayOverrides { get; set; } = true;
    public PostVariationConfig? VariationConfig { get; set; }

    public List<PublishJob> Jobs { get; set; } = [];

    [JsonIgnore]
    public int TotalCount => Jobs.Count;
    [JsonIgnore]
    public int PublishedCount => Jobs.Count(j => j.Status == JobStatus.Published);
    [JsonIgnore]
    public int FailedCount => Jobs.Count(j => j.Status == JobStatus.Failed);
    [JsonIgnore]
    public int SkippedCount => Jobs.Count(j => j.Status == JobStatus.Skipped);
    [JsonIgnore]
    public int CancelledCount => Jobs.Count(j => j.Status == JobStatus.Cancelled);
    [JsonIgnore]
    public int PendingCount => Jobs.Count(j => j.Status == JobStatus.Pending);
    [JsonIgnore]
    public int ActiveCount => Jobs.Count(j => j.IsActive);
    [JsonIgnore]
    public int TerminalCount => Jobs.Count(j => j.IsTerminal);

    [JsonIgnore]
    public double CompletionPercent => TotalCount > 0 ? Math.Round((double)TerminalCount / TotalCount * 100.0, 1) : 0;

    [JsonIgnore]
    public string MediaSummary => SourceType == MediaSourceType.LocalFile
        ? (string.IsNullOrWhiteSpace(LocalFilePath) ? "(no file)" : Path.GetFileName(LocalFilePath))
        : (string.IsNullOrWhiteSpace(PublicMediaUrl) ? "(no URL)" : PublicMediaUrl);
}
