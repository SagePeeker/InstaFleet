using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class GatewayException : Exception
{
    public int? HttpStatusCode { get; }
    public int? MetaErrorCode { get; }
    public int? MetaErrorSubcode { get; }
    public string? FbTraceId { get; }
    public MetaErrorKind ErrorKind { get; }
    public int? EstimatedMinutesToRegain { get; }
    public int? RetryAfterSeconds { get; }

    public GatewayException(
        string message,
        int? httpStatusCode = null,
        int? metaErrorCode = null,
        int? metaErrorSubcode = null,
        string? fbTraceId = null,
        int? estimatedMinutesToRegain = null,
        int? retryAfterSeconds = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        HttpStatusCode = httpStatusCode;
        MetaErrorCode = metaErrorCode;
        MetaErrorSubcode = metaErrorSubcode;
        FbTraceId = fbTraceId;
        EstimatedMinutesToRegain = estimatedMinutesToRegain;
        RetryAfterSeconds = retryAfterSeconds;
        ErrorKind = RateLimitParser.ClassifyError(httpStatusCode, metaErrorCode, metaErrorSubcode);
    }
}

public sealed class QuotaCheckResult
{
    public int QuotaUsed { get; init; }
    public int QuotaTotal { get; init; }
    public RateLimitSnapshot? RateLimit { get; init; }
}

public sealed class ContainerCreationResult
{
    public string ContainerId { get; init; } = string.Empty;
    public string? UploadUri { get; init; }
    public RateLimitSnapshot? RateLimit { get; init; }
}

public sealed class ContainerStatusResult
{
    /// <summary>FINISHED, IN_PROGRESS, ERROR, EXPIRED, PUBLISHED</summary>
    public string StatusCode { get; init; } = string.Empty;
    public string StatusMessage { get; init; } = string.Empty;
    public RateLimitSnapshot? RateLimit { get; init; }
}

public sealed class PublishResult
{
    public string MediaId { get; init; } = string.Empty;
    public string Permalink { get; init; } = string.Empty;
    public RateLimitSnapshot? RateLimit { get; init; }
}

public sealed class AccountSyncResult
{
    public string IgUserId { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Biography { get; init; } = string.Empty;
    public string Website { get; init; } = string.Empty;
    public string ProfilePictureUrl { get; init; } = string.Empty;
    public long FollowersCount { get; init; }
    public long FollowsCount { get; init; }
    public long MediaCount { get; init; }
    public int QuotaUsed { get; init; }
    public int QuotaTotal { get; init; }
    public int AppUsagePercent { get; init; }
    public List<MediaPostRecord> RecentMedia { get; init; } = [];
    public List<CommentRecord> Comments { get; init; } = [];
}

public sealed class TokenExchangeResult
{
    public string AccessToken { get; init; } = string.Empty;
    public DateTimeOffset? ExpiresAt { get; init; }
}

public sealed class CreateContainerRequest
{
    public MediaKind MediaKind { get; init; }
    public MediaSourceType SourceType { get; init; }
    public string? PublicMediaUrl { get; init; }
    public string? LocalFilePath { get; init; }
    public string Caption { get; init; } = string.Empty;
    public string? CoverUrl { get; init; }
    public int ThumbOffsetMs { get; init; }
    public bool ShareToFeed { get; init; } = true;
}

public interface IInstagramGateway
{
    Task<string> TestConnectionAsync(InstagramAccount account, string accessToken, CancellationToken ct);
    Task<AccountSyncResult> SyncAccountAsync(InstagramAccount account, string accessToken, int recentMediaLimit, CancellationToken ct);
    Task<QuotaCheckResult> CheckPublishingLimitAsync(InstagramAccount account, string accessToken, CancellationToken ct);
    Task<ContainerCreationResult> CreateContainerAsync(InstagramAccount account, string accessToken, CreateContainerRequest request, CancellationToken ct);
    Task UploadResumableVideoAsync(
        InstagramAccount account,
        string accessToken,
        string uploadUri,
        string localFilePath,
        long startOffset,
        int chunkSizeBytes,
        Action<long, long>? onProgress,
        CancellationToken ct);
    Task<ContainerStatusResult> GetContainerStatusAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct);
    Task<PublishResult> PublishContainerAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct);
    Task<List<CommentRecord>> FetchCommentsAsync(InstagramAccount account, string accessToken, string igMediaId, string mediaCaptionSnippet, CancellationToken ct);
    Task<string> ReplyToCommentAsync(InstagramAccount account, string accessToken, string igCommentId, string message, CancellationToken ct);
    Task SetCommentHiddenAsync(InstagramAccount account, string accessToken, string igCommentId, bool hide, CancellationToken ct);
    Task DeleteCommentAsync(InstagramAccount account, string accessToken, string igCommentId, CancellationToken ct);
    Task DeleteMediaAsync(InstagramAccount account, string accessToken, string igMediaId, CancellationToken ct);
    Task<TokenExchangeResult> RefreshLongLivedTokenAsync(InstagramAccount account, string accessToken, string? appId, string? appSecret, CancellationToken ct);
}

public sealed class RoutingInstagramGateway : IInstagramGateway
{
    private readonly MetaGraphInstagramGateway _live;
    private readonly DemoInstagramGateway _demo;

    public RoutingInstagramGateway(MetaGraphInstagramGateway live, DemoInstagramGateway demo)
    {
        _live = live;
        _demo = demo;
    }

    private IInstagramGateway Pick(InstagramAccount account) =>
        account.Mode == AccountMode.Demo ? _demo : _live;

    public Task<string> TestConnectionAsync(InstagramAccount account, string accessToken, CancellationToken ct) =>
        Pick(account).TestConnectionAsync(account, accessToken, ct);

    public Task<AccountSyncResult> SyncAccountAsync(InstagramAccount account, string accessToken, int recentMediaLimit, CancellationToken ct) =>
        Pick(account).SyncAccountAsync(account, accessToken, recentMediaLimit, ct);

    public Task<QuotaCheckResult> CheckPublishingLimitAsync(InstagramAccount account, string accessToken, CancellationToken ct) =>
        Pick(account).CheckPublishingLimitAsync(account, accessToken, ct);

    public Task<ContainerCreationResult> CreateContainerAsync(InstagramAccount account, string accessToken, CreateContainerRequest request, CancellationToken ct) =>
        Pick(account).CreateContainerAsync(account, accessToken, request, ct);

    public Task UploadResumableVideoAsync(
        InstagramAccount account, string accessToken, string uploadUri, string localFilePath,
        long startOffset, int chunkSizeBytes, Action<long, long>? onProgress, CancellationToken ct) =>
        Pick(account).UploadResumableVideoAsync(account, accessToken, uploadUri, localFilePath, startOffset, chunkSizeBytes, onProgress, ct);

    public Task<ContainerStatusResult> GetContainerStatusAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct) =>
        Pick(account).GetContainerStatusAsync(account, accessToken, containerId, ct);

    public Task<PublishResult> PublishContainerAsync(InstagramAccount account, string accessToken, string containerId, CancellationToken ct) =>
        Pick(account).PublishContainerAsync(account, accessToken, containerId, ct);

    public Task<List<CommentRecord>> FetchCommentsAsync(InstagramAccount account, string accessToken, string igMediaId, string mediaCaptionSnippet, CancellationToken ct) =>
        Pick(account).FetchCommentsAsync(account, accessToken, igMediaId, mediaCaptionSnippet, ct);

    public Task<string> ReplyToCommentAsync(InstagramAccount account, string accessToken, string igCommentId, string message, CancellationToken ct) =>
        Pick(account).ReplyToCommentAsync(account, accessToken, igCommentId, message, ct);

    public Task SetCommentHiddenAsync(InstagramAccount account, string accessToken, string igCommentId, bool hide, CancellationToken ct) =>
        Pick(account).SetCommentHiddenAsync(account, accessToken, igCommentId, hide, ct);

    public Task DeleteCommentAsync(InstagramAccount account, string accessToken, string igCommentId, CancellationToken ct) =>
        Pick(account).DeleteCommentAsync(account, accessToken, igCommentId, ct);

    public Task DeleteMediaAsync(InstagramAccount account, string accessToken, string igMediaId, CancellationToken ct) =>
        Pick(account).DeleteMediaAsync(account, accessToken, igMediaId, ct);

    public Task<TokenExchangeResult> RefreshLongLivedTokenAsync(InstagramAccount account, string accessToken, string? appId, string? appSecret, CancellationToken ct) =>
        Pick(account).RefreshLongLivedTokenAsync(account, accessToken, appId, appSecret, ct);
}
