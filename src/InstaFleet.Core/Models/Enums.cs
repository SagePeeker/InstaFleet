namespace InstaFleet.Core.Models;

public enum AccountMode
{
    Live,
    Demo
}

public enum AuthProvider
{
    /// <summary>
    /// Facebook Login for Business via graph.facebook.com.
    /// Supports resumable local video upload (rupload.facebook.com) and media deletion.
    /// </summary>
    FacebookBusinessGraph,

    /// <summary>
    /// Instagram API with Instagram Login via graph.instagram.com.
    /// Requires publicly accessible HTTPS media URLs for publishing.
    /// </summary>
    InstagramLoginGraph
}

public enum AccountHealth
{
    Unknown,
    Healthy,
    TokenExpiring,
    RateLimited,
    Error,
    NeedsReauth
}

public enum MediaKind
{
    Reels,
    Video,
    Image,
    Story
}

public enum MediaSourceType
{
    LocalFile,
    PublicUrl
}

public enum JobStatus
{
    Pending,
    QuotaCheck,
    Initializing,
    Uploading,
    Processing,
    Publishing,
    Published,
    Failed,
    Skipped,
    Cancelled
}

public enum CampaignStatus
{
    Draft,
    Running,
    Paused,
    Completed,
    CompletedWithErrors,
    Cancelled
}

public enum AuditLevel
{
    Info,
    Success,
    Warning,
    Error
}

public enum CommentBulkActionType
{
    Reply,
    Hide,
    Unhide,
    Delete
}
