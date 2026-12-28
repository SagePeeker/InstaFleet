namespace InstaFleet.Core.Models;

public sealed class AppSettings
{
    public string GraphApiVersion { get; set; } = "v27.0";
    public string MetaAppId { get; set; } = string.Empty;
    public string EncryptedMetaAppSecret { get; set; } = string.Empty;
    public string InstagramAppId { get; set; } = string.Empty;
    public string EncryptedInstagramAppSecret { get; set; } = string.Empty;
    public string UnifiedLoginConfigId { get; set; } = string.Empty;
    public string CustomOAuthRedirectUri { get; set; } = string.Empty;
    public int OAuthCallbackPort { get; set; } = 47822;

    public int DefaultStaggerSeconds { get; set; } = 15;
    public int DefaultMaxConcurrency { get; set; } = 2;
    public int DefaultMaxRetries { get; set; } = 3;
    public int DefaultPublishQuotaFallback { get; set; } = 100;
    public int PollIntervalSeconds { get; set; } = 5;
    public int PollTimeoutSeconds { get; set; } = 300;
    public int RequestTimeoutSeconds { get; set; } = 60;
    public int ChunkSizeMb { get; set; } = 4;
    public int DuplicateWarningThreshold { get; set; } = 5;

    public string FfmpegPath { get; set; } = string.Empty;
    public bool KeepRenderedVideos { get; set; }

    public int SyncPort { get; set; } = 47821;
    public string EncryptedSyncCode { get; set; } = string.Empty;
    public bool SyncIncludeTokens { get; set; } = true;
    public DateTimeOffset? LastDeviceSyncAt { get; set; }

    public bool HasCompletedSetupWizard { get; set; }
    public string PreferredSetupMode { get; set; } = "UNIFIED";
}
