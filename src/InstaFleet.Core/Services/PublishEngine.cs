using System.Collections.Concurrent;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class PublishEngine
{
    private readonly IInstagramGateway _gateway;
    private readonly ISecretProtector _protector;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly Func<string, InstagramAccount?> _accountLookup;
    private readonly Func<Task> _persistAsync;
    private readonly IOverlayMediaBaker? _overlayBaker;
    private readonly object? _stateSyncRoot;

    private readonly ConcurrentDictionary<string, CampaignRunnerHandle> _runners = new();

    public event Action<PublishCampaign>? CampaignUpdated;
    public event Action<PublishJob>? JobUpdated;
    public event Action<AuditEntry>? AuditLogged;

    private sealed class CampaignRunnerHandle
    {
        public CancellationTokenSource Cts { get; } = new();
        public Task? ExecutionTask { get; set; }
        public volatile bool PauseRequested;
    }

    public PublishEngine(
        IInstagramGateway gateway,
        ISecretProtector protector,
        Func<AppSettings> settingsProvider,
        Func<string, InstagramAccount?> accountLookup,
        Func<Task> persistAsync,
        IOverlayMediaBaker? overlayBaker = null,
        object? stateSyncRoot = null)
    {
        _gateway = gateway;
        _protector = protector;
        _settingsProvider = settingsProvider;
        _accountLookup = accountLookup;
        _persistAsync = persistAsync;
        _overlayBaker = overlayBaker;
        _stateSyncRoot = stateSyncRoot;
    }

    public bool IsRunning(string campaignId) =>
        _runners.TryGetValue(campaignId, out var h) && h.ExecutionTask is { IsCompleted: false };

    public PublishCampaign BuildCampaign(
        string name,
        MediaKind mediaKind,
        MediaSourceType sourceType,
        string localFilePath,
        string publicMediaUrl,
        string mediaSha256,
        long mediaFileSizeBytes,
        string captionTemplate,
        string hashtags,
        string coverUrl,
        int thumbOffsetMs,
        bool shareToFeed,
        int staggerSeconds,
        int maxConcurrency,
        int maxRetries,
        bool respectDailyQuota,
        bool dryRun,
        IReadOnlyList<InstagramAccount> targetAccounts,
        OverlayConfig? globalOverlay = null,
        bool useAccountOverlayOverrides = true,
        PostVariationConfig? variationConfig = null)
    {
        var staggerMin = Math.Clamp(staggerSeconds, 0, 3600);
        var staggerMax = variationConfig is { Enabled: true } && variationConfig.StaggerMaxSeconds > staggerMin
            ? Math.Clamp(variationConfig.StaggerMaxSeconds, staggerMin, 3600)
            : 0;

        var campaign = new PublishCampaign
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"Campaign {DateTime.Now:MMM dd HH:mm}" : name.Trim(),
            Status = CampaignStatus.Draft,
            MediaKind = mediaKind,
            SourceType = sourceType,
            LocalFilePath = localFilePath?.Trim() ?? string.Empty,
            PublicMediaUrl = publicMediaUrl?.Trim() ?? string.Empty,
            MediaSha256 = mediaSha256 ?? string.Empty,
            MediaFileSizeBytes = mediaFileSizeBytes,
            CaptionTemplate = captionTemplate ?? string.Empty,
            Hashtags = hashtags ?? string.Empty,
            CoverUrl = coverUrl?.Trim() ?? string.Empty,
            ThumbOffsetMs = Math.Max(0, thumbOffsetMs),
            ShareToFeed = shareToFeed,
            StaggerSeconds = staggerMin,
            StaggerMaxSeconds = staggerMax,
            MaxConcurrency = Math.Clamp(maxConcurrency, 1, 10),
            MaxRetries = Math.Clamp(maxRetries, 0, 5),
            RespectDailyQuota = respectDailyQuota,
            DryRun = dryRun,
            GlobalOverlay = globalOverlay?.Clone(),
            UseAccountOverlayOverrides = useAccountOverlayOverrides,
            VariationConfig = variationConfig?.Clone()
        };

        var orderedTargets = PostVariationEngine.OrderAccounts(targetAccounts, campaign.VariationConfig);
        var seenAccounts = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < orderedTargets.Count; i++)
        {
            var acc = orderedTargets[i];
            if (!seenAccounts.Add(acc.Id)) continue; // Hard guard against duplicate account rows in one campaign.

            var caption = PostVariationEngine.RenderVariedCaption(
                campaign.CaptionTemplate, campaign.Hashtags, campaign.VariationConfig, acc, i);
            var variantSummary = PostVariationEngine.BuildVariantSummary(campaign.VariationConfig, acc, i);
            var keySource = string.IsNullOrEmpty(campaign.MediaSha256)
                ? (campaign.SourceType == MediaSourceType.LocalFile ? campaign.LocalFilePath : campaign.PublicMediaUrl)
                : campaign.MediaSha256;

            campaign.Jobs.Add(new PublishJob
            {
                CampaignId = campaign.Id,
                AccountId = acc.Id,
                IgUserId = acc.IgUserId,
                AccountUsername = acc.Username,
                AccountGroup = acc.Group,
                AccountMode = acc.Mode,
                AuthProvider = acc.AuthProvider,
                ResolvedCaption = caption,
                VariantSummary = variantSummary,
                IdempotencyKey = $"{campaign.Id}:{acc.Id}:{keySource}",
                Status = JobStatus.Pending,
                QuotaTotal = acc.QuotaTotal > 0 ? acc.QuotaTotal : 100
            });
        }

        return campaign;
    }

    public Task StartOrResumeAsync(PublishCampaign campaign)
    {
        if (IsRunning(campaign.Id))
            return Task.CompletedTask;

        var handle = new CampaignRunnerHandle();
        _runners[campaign.Id] = handle;

        campaign.Status = CampaignStatus.Running;
        campaign.StartedAt ??= DateTimeOffset.UtcNow;
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        CampaignUpdated?.Invoke(campaign);

        Log(AuditLevel.Info, "Publisher", "", campaign.Id,
            $"Started campaign '{campaign.Name}' ({campaign.Jobs.Count(j => j.Status == JobStatus.Pending || j.IsActive)} actionable / {campaign.TotalCount} total, stagger {campaign.StaggerSeconds}s, concurrency {campaign.MaxConcurrency}{(campaign.DryRun ? ", DRY-RUN" : "")}).");

        handle.ExecutionTask = Task.Run(() => RunCampaignInternalAsync(campaign, handle));
        return handle.ExecutionTask;
    }

    public void RequestPause(string campaignId)
    {
        if (_runners.TryGetValue(campaignId, out var handle))
        {
            handle.PauseRequested = true;
            handle.Cts.Cancel();
        }
    }

    public void RequestCancel(PublishCampaign campaign)
    {
        if (_runners.TryGetValue(campaign.Id, out var handle))
        {
            handle.PauseRequested = false;
            handle.Cts.Cancel();
        }

        foreach (var job in campaign.Jobs.Where(j => j.Status == JobStatus.Pending))
        {
            TransitionJob(job, JobStatus.Cancelled, "Cancelled before execution.", 0);
        }

        campaign.Status = CampaignStatus.Cancelled;
        campaign.CompletedAt = DateTimeOffset.UtcNow;
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        CampaignUpdated?.Invoke(campaign);
        Log(AuditLevel.Warning, "Publisher", "", campaign.Id, $"Cancelled campaign '{campaign.Name}'.");
        _ = _persistAsync();
    }

    public int ResetFailedJobsForRetry(PublishCampaign campaign)
    {
        var count = 0;
        foreach (var job in campaign.Jobs.Where(j => j.Status == JobStatus.Failed))
        {
            // Keep ContainerId/UploadBytesSent so if container already exists and only publish timed out,
            // we resume safely without creating a duplicate post!
            job.Status = JobStatus.Pending;
            job.ErrorMessage = string.Empty;
            job.HttpStatusCode = null;
            job.MetaErrorCode = null;
            job.MetaErrorSubcode = null;
            job.NextRetryAt = null;
            job.CompletedAt = null;
            job.UpdatedAt = DateTimeOffset.UtcNow;
                    if (_stateSyncRoot is not null)
                    {
                        lock (_stateSyncRoot) { job.AddTimelineEvent(JobStatus.Pending, "Queued for retry by user."); }
                    }
                    else
                    {
                        job.AddTimelineEvent(JobStatus.Pending, "Queued for retry by user.");
                    }
            JobUpdated?.Invoke(job);
            count++;
        }

        if (count > 0)
        {
            campaign.Status = CampaignStatus.Paused;
            campaign.UpdatedAt = DateTimeOffset.UtcNow;
            CampaignUpdated?.Invoke(campaign);
            _ = _persistAsync();
        }
        return count;
    }

    private async Task RunCampaignInternalAsync(PublishCampaign campaign, CampaignRunnerHandle handle)
    {
        var ct = handle.Cts.Token;
        var settings = _settingsProvider();
        var concurrency = Math.Clamp(campaign.MaxConcurrency, 1, 10);
        using var gate = new SemaphoreSlim(concurrency, concurrency);
        var staggerGate = new SemaphoreSlim(1, 1);
        var nextAllowedStart = DateTimeOffset.MinValue;

        try
        {
            var actionable = campaign.Jobs
                .Where(j => j.Status is JobStatus.Pending || j.IsActive)
                .ToList();

            var tasks = new List<Task>(actionable.Count);
            foreach (var job in actionable)
            {
                if (ct.IsCancellationRequested) break;

                // Acquire concurrency slot first, then enforce global stagger spacing between account starts.
                await gate.WaitAsync(ct).ConfigureAwait(false);

                var jobRef = job;
                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        await EnforceStaggerAsync(campaign.StaggerSeconds, campaign.StaggerMaxSeconds, staggerGate, () => nextAllowedStart, v => nextAllowedStart = v, ct).ConfigureAwait(false);
                        await ExecuteSingleJobAsync(campaign, jobRef, settings, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        // Leave active job resumable for next Resume click unless full cancel was requested.
                        if (!handle.PauseRequested && jobRef.Status == JobStatus.Pending)
                            TransitionJob(jobRef, JobStatus.Cancelled, "Cancelled.", 0);
                        else if (handle.PauseRequested && !jobRef.IsTerminal)
                            TransitionJob(jobRef, JobStatus.Pending, "Paused cleanly; will resume from saved checkpoint.", jobRef.ProgressPercent);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, ct));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on pause/cancel.
        }
        finally
        {
            if (handle.PauseRequested)
            {
                campaign.Status = CampaignStatus.Paused;
                Log(AuditLevel.Info, "Publisher", "", campaign.Id, $"Paused campaign '{campaign.Name}' ({campaign.PublishedCount} published, {campaign.PendingCount} pending).");
            }
            else if (ct.IsCancellationRequested)
            {
                campaign.Status = CampaignStatus.Cancelled;
            }
            else
            {
                campaign.CompletedAt = DateTimeOffset.UtcNow;
                campaign.Status = campaign.FailedCount > 0 ? CampaignStatus.CompletedWithErrors : CampaignStatus.Completed;
                Log(campaign.FailedCount > 0 ? AuditLevel.Warning : AuditLevel.Success, "Publisher", "", campaign.Id,
                    $"Finished campaign '{campaign.Name}': {campaign.PublishedCount} published, {campaign.FailedCount} failed, {campaign.SkippedCount} skipped.");
            }

            campaign.UpdatedAt = DateTimeOffset.UtcNow;
            CampaignUpdated?.Invoke(campaign);
            _runners.TryRemove(campaign.Id, out _);
            await _persistAsync().ConfigureAwait(false);
        }
    }

    private static async Task EnforceStaggerAsync(
        int staggerSeconds,
        int staggerMaxSeconds,
        SemaphoreSlim staggerGate,
        Func<DateTimeOffset> getNext,
        Action<DateTimeOffset> setNext,
        CancellationToken ct)
    {
        if (staggerSeconds <= 0 && staggerMaxSeconds <= 0) return;

        await staggerGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var scheduled = getNext();
            var delay = scheduled - now;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            var nextGap = PostVariationEngine.PickStaggerDelaySeconds(staggerSeconds, staggerMaxSeconds);
            setNext(DateTimeOffset.UtcNow.AddSeconds(nextGap));
        }
        finally
        {
            staggerGate.Release();
        }
    }

    private async Task ExecuteSingleJobAsync(PublishCampaign campaign, PublishJob job, AppSettings settings, CancellationToken ct)
    {
        // Hard idempotency guard: never re-publish an already completed job.
        if (job.Status == JobStatus.Published || !string.IsNullOrEmpty(job.PublishedMediaId))
        {
            if (job.Status != JobStatus.Published)
                TransitionJob(job, JobStatus.Published, "Recovered already-published media ID; skipped duplicate publish.", 100);
            return;
        }

        var account = _accountLookup(job.AccountId);
        if (account is null)
        {
            FailJob(job, "Account was removed from InstaFleet before publishing.", null, null, null);
            return;
        }

        string token = string.Empty;
        if (account.Mode == AccountMode.Live)
        {
            try
            {
                token = _protector.Unprotect(account.EncryptedAccessToken);
            }
            catch (Exception ex)
            {
                FailJob(job, ex.Message, null, 190, null);
                return;
            }
            if (string.IsNullOrWhiteSpace(token))
            {
                FailJob(job, "Missing or unreadable DPAPI access token. Re-enter token in Accounts.", 401, 190, null);
                return;
            }
        }

        // Compatibility pre-flight check before making any API call.
        if (campaign.SourceType == MediaSourceType.LocalFile && account.Mode == AccountMode.Live)
        {
            if (account.AuthProvider != AuthProvider.FacebookBusinessGraph)
            {
                SkipJob(job, "Local video resumable upload requires Facebook Login for Business. Use a public HTTPS URL for Instagram Login accounts.");
                return;
            }
            if (campaign.MediaKind == MediaKind.Image)
            {
                SkipJob(job, "Meta API requires a publicly accessible HTTPS URL for Image posts.");
                return;
            }
        }

        // Determine effective per-account overlay (global vs account override) ONCE per job execution.
        var jobIndex = Math.Max(0, campaign.Jobs.IndexOf(job));
        var effectiveOverlay = OverlayConfigResolver.Resolve(
            campaign.GlobalOverlay,
            campaign.UseAccountOverlayOverrides,
            account,
            jobIndex,
            campaign.MediaSha256,
            campaign.VariationConfig);

        var effectiveLocalFile = campaign.LocalFilePath;
        var effectiveFileSize = campaign.MediaFileSizeBytes;
        string? tempRenderedMediaToClean = null;

        if (!string.IsNullOrEmpty(job.RenderedMediaPath) && File.Exists(job.RenderedMediaPath))
        {
            effectiveLocalFile = job.RenderedMediaPath;
            effectiveFileSize = new FileInfo(job.RenderedMediaPath).Length;
            tempRenderedMediaToClean = job.RenderedMediaPath;
        }
        else if (effectiveOverlay is not null)
        {
            if (account.Mode == AccountMode.Live && campaign.SourceType == MediaSourceType.PublicUrl)
            {
                SkipJob(job, "Overlays require a Local File so InstaFleet can render and upload the per-account video/image.");
                return;
            }
            if (account.Mode == AccountMode.Live && account.AuthProvider != AuthProvider.FacebookBusinessGraph)
            {
                SkipJob(job, "Uploading overlaid local media requires Facebook Login for Business (graph.facebook.com).");
                return;
            }
            if (_overlayBaker is not null && string.IsNullOrEmpty(job.ContainerId))
            {
                try
                {
                    var isDryOrDemoVideoNoFfmpeg = campaign.DryRun
                        || (account.Mode == AccountMode.Demo && campaign.MediaKind != MediaKind.Image && VideoOverlayCompositor.FindFfmpegExecutable(settings.FfmpegPath) is null)
                        || (account.Mode == AccountMode.Demo && campaign.SourceType == MediaSourceType.PublicUrl);

                    TransitionJob(job, JobStatus.Initializing, $"Rendering {effectiveOverlay.SourceLabel.ToLowerInvariant()} overlay ({effectiveOverlay.LayoutMode})...", 15);
                    var baked = await _overlayBaker.BakeOverlayAsync(
                        campaign.LocalFilePath,
                        campaign.MediaKind,
                        effectiveOverlay,
                        VideoOverlayCompositor.DefaultCacheDirectory,
                        settings.FfmpegPath,
                        dryRunOnly: isDryOrDemoVideoNoFfmpeg,
                        ct).ConfigureAwait(false);

                    job.OverlayApplied = true;
                    job.OverlaySourceLabel = effectiveOverlay.SourceLabel;
                    job.RenderedOverlayPath = baked.OverlayPngPath;
                    if (!isDryOrDemoVideoNoFfmpeg && File.Exists(baked.OutputMediaPath))
                    {
                        effectiveLocalFile = baked.OutputMediaPath;
                        effectiveFileSize = new FileInfo(baked.OutputMediaPath).Length;
                        job.RenderedMediaPath = baked.OutputMediaPath;
                        tempRenderedMediaToClean = baked.OutputMediaPath;
                    }
                    await _persistAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    FailJob(job, $"Overlay render error: {ex.Message}", null, null, null);
                    return;
                }
            }
        }

        job.StartedAt ??= DateTimeOffset.UtcNow;

        for (var attempt = Math.Max(1, job.Attempts + 1); attempt <= campaign.MaxRetries + 1; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            job.Attempts = attempt;

            try
            {
                // STEP 1: Live quota check (if enabled and no container yet)
                if (campaign.RespectDailyQuota && string.IsNullOrEmpty(job.ContainerId))
                {
                    TransitionJob(job, JobStatus.QuotaCheck, $"Checking 24h publishing quota (attempt {attempt})...", 10);
                    await _persistAsync().ConfigureAwait(false);

                    var quota = await _gateway.CheckPublishingLimitAsync(account, token, ct).ConfigureAwait(false);
                    job.QuotaBeforeRun = quota.QuotaUsed;
                    job.QuotaTotal = quota.QuotaTotal > 0 ? quota.QuotaTotal : job.QuotaTotal;
                    account.QuotaUsed = quota.QuotaUsed;
                    account.QuotaTotal = job.QuotaTotal;
                    if (quota.RateLimit is not null)
                        account.AppUsagePercent = quota.RateLimit.MaxPercent;

                    if (quota.QuotaUsed >= quota.QuotaTotal && quota.QuotaTotal > 0)
                    {
                        SkipJob(job, $"Daily publishing quota reached ({quota.QuotaUsed}/{quota.QuotaTotal}).");
                        return;
                    }
                }

                // Dry-Run stops cleanly right after quota check & validation without touching live Instagram feeds!
                if (campaign.DryRun)
                {
                    TransitionJob(job, JobStatus.Initializing, "[DRY-RUN] Verified caption, media, and quota — skipping live publish.", 50);
                    await Task.Delay(80, ct).ConfigureAwait(false);
                    job.CompletedAt = DateTimeOffset.UtcNow;
                    job.PublishedMediaId = $"dryrun_{job.Id[..8]}";
                    TransitionJob(job, JobStatus.Published, "[DRY-RUN] Simulation succeeded (no post created on Instagram).", 100);
                    account.LastPostStatus = "Dry-Run OK";
                    await _persistAsync().ConfigureAwait(false);
                    return;
                }

                // STEP 2: Create container (only if not already created on an earlier attempt/run)
                if (string.IsNullOrEmpty(job.ContainerId))
                {
                    TransitionJob(job, JobStatus.Initializing, "Creating Instagram media container...", 20);
                    await _persistAsync().ConfigureAwait(false);

                    var created = await _gateway.CreateContainerAsync(account, token, new CreateContainerRequest
                    {
                        MediaKind = campaign.MediaKind,
                        SourceType = campaign.SourceType,
                        LocalFilePath = effectiveLocalFile,
                        PublicMediaUrl = campaign.PublicMediaUrl,
                        Caption = job.ResolvedCaption,
                        CoverUrl = string.IsNullOrWhiteSpace(campaign.CoverUrl) ? null : campaign.CoverUrl,
                        ThumbOffsetMs = campaign.ThumbOffsetMs,
                        ShareToFeed = campaign.ShareToFeed
                    }, ct).ConfigureAwait(false);

                    job.ContainerId = created.ContainerId;
                    job.UploadUri = created.UploadUri ?? string.Empty;
                    job.UploadTotalBytes = effectiveFileSize;
                    if (created.RateLimit is not null)
                        account.AppUsagePercent = created.RateLimit.MaxPercent;

                    await _persistAsync().ConfigureAwait(false);
                }

                // STEP 3: Upload local file chunks (resumable flow)
                if (campaign.SourceType == MediaSourceType.LocalFile
                    && !string.IsNullOrEmpty(job.UploadUri)
                    && (job.UploadTotalBytes <= 0 || job.UploadBytesSent < job.UploadTotalBytes))
                {
                    TransitionJob(job, JobStatus.Uploading, $"Uploading video ({MediaValidationResult.FormatBytes(job.UploadBytesSent)} / {MediaValidationResult.FormatBytes(effectiveFileSize)})...", 30);
                    var chunkSize = Math.Clamp(settings.ChunkSizeMb, 1, 16) * 1024 * 1024;
                    await _gateway.UploadResumableVideoAsync(
                        account,
                        token,
                        job.UploadUri,
                        effectiveLocalFile,
                        job.UploadBytesSent,
                        chunkSize,
                        (sent, total) =>
                        {
                            job.UploadBytesSent = sent;
                            job.UploadTotalBytes = total;
                            var pct = 30 + (int)Math.Round((double)sent / Math.Max(1, total) * 35.0);
                            job.ProgressPercent = Math.Clamp(pct, 30, 65);
                            job.UpdatedAt = DateTimeOffset.UtcNow;
                            JobUpdated?.Invoke(job);
                        },
                        ct).ConfigureAwait(false);

                    await _persistAsync().ConfigureAwait(false);
                }

                // STEP 4: Poll container processing status
                TransitionJob(job, JobStatus.Processing, "Waiting for Instagram video/media processing...", 70);
                var pollDeadline = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(settings.PollTimeoutSeconds, 30, 900));
                var pollInterval = TimeSpan.FromSeconds(account.Mode == AccountMode.Demo ? 0.15 : Math.Clamp(settings.PollIntervalSeconds, 2, 30));

                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var status = await _gateway.GetContainerStatusAsync(account, token, job.ContainerId, ct).ConfigureAwait(false);
                    var code = status.StatusCode.ToUpperInvariant();
                    if (code is "FINISHED")
                        break;
                    if (code is "PUBLISHED")
                    {
                        job.CompletedAt = DateTimeOffset.UtcNow;
                        TransitionJob(job, JobStatus.Published, "Container already marked PUBLISHED by Meta.", 100);
                        account.LastPostedAt = DateTimeOffset.UtcNow;
                        account.LastPostStatus = "Published";
                        await _persistAsync().ConfigureAwait(false);
                        return;
                    }
                    if (code is "ERROR" or "EXPIRED")
                    {
                        // Clear expired/errored container so retry can initialize a clean container.
                        var msg = string.IsNullOrWhiteSpace(status.StatusMessage)
                            ? $"Meta container status: {code}"
                            : $"Meta container {code}: {status.StatusMessage}";
                        if (code == "EXPIRED") job.ContainerId = string.Empty;
                        throw new GatewayException(msg, httpStatusCode: 400);
                    }

                    if (DateTimeOffset.UtcNow >= pollDeadline)
                        throw new GatewayException($"Timed out waiting for Instagram to process container {job.ContainerId}.", httpStatusCode: 408);

                    await Task.Delay(pollInterval, ct).ConfigureAwait(false);
                }

                // STEP 5: Final publish trigger
                TransitionJob(job, JobStatus.Publishing, "Publishing container to Instagram profile...", 90);
                await _persistAsync().ConfigureAwait(false);

                var published = await _gateway.PublishContainerAsync(account, token, job.ContainerId, ct).ConfigureAwait(false);
                job.PublishedMediaId = published.MediaId;
                job.Permalink = published.Permalink;
                job.HttpStatusCode = 200;
                job.MetaErrorCode = null;
                job.MetaErrorSubcode = null;
                job.ErrorMessage = string.Empty;
                job.CompletedAt = DateTimeOffset.UtcNow;

                account.QuotaUsed = Math.Min(account.QuotaTotal, account.QuotaUsed + 1);
                account.LastPostedAt = DateTimeOffset.UtcNow;
                account.LastPostStatus = "Published";
                if (account.Health == AccountHealth.Unknown) account.Health = AccountHealth.Healthy;
                if (published.RateLimit is not null)
                    account.AppUsagePercent = published.RateLimit.MaxPercent;

                TransitionJob(job, JobStatus.Published, $"Published (media ID: {published.MediaId}){(job.OverlayApplied ? $" [overlay: {job.OverlaySourceLabel}]" : "")}.", 100);
                Log(AuditLevel.Success, "Publisher", account.Username, campaign.Id,
                    $"Published to {account.Handle} ({account.Mode}) — ID {published.MediaId}.");

                // Keep disk usage tiny by removing baked video after confirmed publish unless user opts to keep it.
                if (!settings.KeepRenderedVideos && !string.IsNullOrEmpty(tempRenderedMediaToClean) && File.Exists(tempRenderedMediaToClean))
                {
                    try { File.Delete(tempRenderedMediaToClean); job.RenderedMediaPath = string.Empty; } catch { }
                }

                await _persistAsync().ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (GatewayException ex)
            {
                job.HttpStatusCode = ex.HttpStatusCode;
                job.MetaErrorCode = ex.MetaErrorCode;
                job.MetaErrorSubcode = ex.MetaErrorSubcode;
                job.ErrorMessage = WindowsDpapiSecretProtector.Redact(ex.Message, token);

                if (ex.ErrorKind == MetaErrorKind.TokenExpired)
                {
                    account.Health = AccountHealth.NeedsReauth;
                    account.LastError = job.ErrorMessage;
                    account.LastPostStatus = "Failed (Token)";
                    FailJob(job, job.ErrorMessage, ex.HttpStatusCode, ex.MetaErrorCode, ex.MetaErrorSubcode);
                    return;
                }
                if (ex.ErrorKind == MetaErrorKind.QuotaExceeded)
                {
                    account.Health = AccountHealth.RateLimited;
                    account.LastError = job.ErrorMessage;
                    SkipJob(job, $"Meta daily quota exceeded (subcode 2207042): {job.ErrorMessage}");
                    return;
                }
                if (ex.ErrorKind == MetaErrorKind.RateLimit)
                {
                    account.Health = AccountHealth.RateLimited;
                }

                var canRetry = ex.ErrorKind is MetaErrorKind.Transient or MetaErrorKind.RateLimit
                               && attempt <= campaign.MaxRetries;
                if (!canRetry)
                {
                    account.LastError = job.ErrorMessage;
                    account.LastPostStatus = "Failed";
                    FailJob(job, job.ErrorMessage, ex.HttpStatusCode, ex.MetaErrorCode, ex.MetaErrorSubcode);
                    return;
                }

                var delay = account.Mode == AccountMode.Demo
                    ? TimeSpan.FromMilliseconds(220)
                    : RateLimitParser.ComputeBackoff(attempt, ex.ErrorKind, ex.RetryAfterSeconds, ex.EstimatedMinutesToRegain);
                job.NextRetryAt = DateTimeOffset.UtcNow.Add(delay);
                if (_stateSyncRoot is not null)
                {
                    lock (_stateSyncRoot)
                    {
                        job.AddTimelineEvent(job.Status, $"Retry {attempt}/{campaign.MaxRetries} in {delay.TotalSeconds:0.0}s after {ex.ErrorKind}: {job.ErrorMessage}");
                    }
                }
                else
                {
                    job.AddTimelineEvent(job.Status, $"Retry {attempt}/{campaign.MaxRetries} in {delay.TotalSeconds:0.0}s after {ex.ErrorKind}: {job.ErrorMessage}");
                }
                JobUpdated?.Invoke(job);
                await _persistAsync().ConfigureAwait(false);
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var safeMsg = WindowsDpapiSecretProtector.Redact(ex.Message, token);
                FailJob(job, $"Unexpected error: {safeMsg}", null, null, null);
                return;
            }
        }
    }

    private void TransitionJob(PublishJob job, JobStatus status, string message, int progress)
    {
        if (_stateSyncRoot is not null)
        {
            lock (_stateSyncRoot)
            {
                job.Status = status;
                job.ProgressPercent = progress;
                job.UpdatedAt = DateTimeOffset.UtcNow;
                job.AddTimelineEvent(status, message);
            }
        }
        else
        {
            job.Status = status;
            job.ProgressPercent = progress;
            job.UpdatedAt = DateTimeOffset.UtcNow;
            job.AddTimelineEvent(status, message);
        }
        JobUpdated?.Invoke(job);
    }

    private void SkipJob(PublishJob job, string reason)
    {
        job.ErrorMessage = reason;
        job.CompletedAt = DateTimeOffset.UtcNow;
        TransitionJob(job, JobStatus.Skipped, reason, 0);
        Log(AuditLevel.Warning, "Publisher", job.AccountUsername, job.CampaignId, $"Skipped @{job.AccountUsername}: {reason}");
        _ = _persistAsync();
    }

    private void FailJob(PublishJob job, string reason, int? httpStatus, int? code, int? subcode)
    {
        job.HttpStatusCode = httpStatus;
        job.MetaErrorCode = code;
        job.MetaErrorSubcode = subcode;
        job.ErrorMessage = reason;
        job.CompletedAt = DateTimeOffset.UtcNow;
        TransitionJob(job, JobStatus.Failed, reason, job.ProgressPercent);
        Log(AuditLevel.Error, "Publisher", job.AccountUsername, job.CampaignId, $"Failed @{job.AccountUsername}: {reason}");
        _ = _persistAsync();
    }

    private void Log(AuditLevel level, string category, string username, string campaignId, string message)
    {
        AuditLogged?.Invoke(new AuditEntry
        {
            Level = level,
            Category = category,
            AccountUsername = username,
            CampaignId = campaignId,
            Message = message
        });
    }
}
