using InstaFleet.Core.Models;
using InstaFleet.Core.Security;

namespace InstaFleet.Core.Services;

public sealed class BulkModerationSummary
{
    public int Succeeded { get; set; }
    public int Failed { get; set; }
    public List<string> Errors { get; } = [];
}

public sealed class BulkModerationEngine
{
    private readonly IInstagramGateway _gateway;
    private readonly ISecretProtector _protector;
    private readonly Func<string, InstagramAccount?> _accountLookup;

    public event Action<AuditEntry>? AuditLogged;

    public BulkModerationEngine(
        IInstagramGateway gateway,
        ISecretProtector protector,
        Func<string, InstagramAccount?> accountLookup)
    {
        _gateway = gateway;
        _protector = protector;
        _accountLookup = accountLookup;
    }

    public async Task<BulkModerationSummary> ExecuteCommentActionAsync(
        IReadOnlyList<CommentRecord> comments,
        CommentBulkActionType action,
        string? replyTemplate,
        int staggerSeconds,
        Action<int, int, CommentRecord>? onProgress,
        CancellationToken ct)
    {
        var summary = new BulkModerationSummary();
        for (var i = 0; i < comments.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var comment = comments[i];
            var account = _accountLookup(comment.AccountId);
            if (account is null)
            {
                summary.Failed++;
                comment.LastActionStatus = "Failed: account not found";
                summary.Errors.Add($"@{comment.AccountUsername}: account removed.");
                continue;
            }

            var token = string.Empty;
            if (account.Mode == AccountMode.Live)
            {
                try { token = _protector.Unprotect(account.EncryptedAccessToken); }
                catch (Exception ex)
                {
                    summary.Failed++;
                    comment.LastActionStatus = "Failed: token error";
                    summary.Errors.Add($"@{account.Username}: {ex.Message}");
                    continue;
                }
            }

            try
            {
                switch (action)
                {
                    case CommentBulkActionType.Reply:
                        var msg = CaptionTemplateEngine.Render(replyTemplate, account, i, null, comment.AuthorUsername);
                        if (string.IsNullOrWhiteSpace(msg))
                            throw new GatewayException("Reply message cannot be empty.");
                        var repId = await _gateway.ReplyToCommentAsync(account, token, comment.IgCommentId, msg, ct).ConfigureAwait(false);
                        comment.Replies.Add(new CommentReplyRecord
                        {
                            IgCommentId = repId,
                            AuthorUsername = account.Username,
                            Text = msg,
                            Timestamp = DateTimeOffset.UtcNow
                        });
                        comment.HasOwnerReply = true;
                        comment.LastActionStatus = "Replied";
                        break;

                    case CommentBulkActionType.Hide:
                        await _gateway.SetCommentHiddenAsync(account, token, comment.IgCommentId, true, ct).ConfigureAwait(false);
                        comment.IsHidden = true;
                        comment.LastActionStatus = "Hidden";
                        break;

                    case CommentBulkActionType.Unhide:
                        await _gateway.SetCommentHiddenAsync(account, token, comment.IgCommentId, false, ct).ConfigureAwait(false);
                        comment.IsHidden = false;
                        comment.LastActionStatus = "Visible";
                        break;

                    case CommentBulkActionType.Delete:
                        await _gateway.DeleteCommentAsync(account, token, comment.IgCommentId, ct).ConfigureAwait(false);
                        comment.IsDeleted = true;
                        comment.LastActionStatus = "Deleted";
                        break;
                }

                summary.Succeeded++;
                AuditLogged?.Invoke(new AuditEntry
                {
                    Level = AuditLevel.Success,
                    Category = "Moderation",
                    AccountUsername = account.Username,
                    Message = $"{action} comment {comment.IgCommentId} by @{comment.AuthorUsername} ({account.Mode})."
                });
            }
            catch (Exception ex)
            {
                var safe = WindowsDpapiSecretProtector.Redact(ex.Message, token);
                summary.Failed++;
                comment.LastActionStatus = $"Error: {safe}";
                summary.Errors.Add($"@{account.Username} ({comment.IgCommentId}): {safe}");
                AuditLogged?.Invoke(new AuditEntry
                {
                    Level = AuditLevel.Error,
                    Category = "Moderation",
                    AccountUsername = account.Username,
                    Message = $"Failed {action} on {comment.IgCommentId}: {safe}"
                });
            }

            onProgress?.Invoke(i + 1, comments.Count, comment);
            if (staggerSeconds > 0 && i < comments.Count - 1 && account.Mode == AccountMode.Live)
                await Task.Delay(TimeSpan.FromSeconds(staggerSeconds), ct).ConfigureAwait(false);
        }

        return summary;
    }

    public async Task<BulkModerationSummary> DeleteMediaAsync(
        IReadOnlyList<MediaPostRecord> posts,
        CancellationToken ct)
    {
        var summary = new BulkModerationSummary();
        foreach (var post in posts)
        {
            ct.ThrowIfCancellationRequested();
            var account = _accountLookup(post.AccountId);
            if (account is null)
            {
                summary.Failed++;
                summary.Errors.Add($"@{post.AccountUsername}: account not found.");
                continue;
            }
            var token = account.Mode == AccountMode.Live ? _protector.Unprotect(account.EncryptedAccessToken) : string.Empty;
            try
            {
                await _gateway.DeleteMediaAsync(account, token, post.IgMediaId, ct).ConfigureAwait(false);
                summary.Succeeded++;
                AuditLogged?.Invoke(new AuditEntry
                {
                    Level = AuditLevel.Warning,
                    Category = "Media",
                    AccountUsername = account.Username,
                    Message = $"Deleted media {post.IgMediaId} ({account.Mode})."
                });
            }
            catch (Exception ex)
            {
                var safe = WindowsDpapiSecretProtector.Redact(ex.Message, token);
                summary.Failed++;
                summary.Errors.Add($"@{account.Username} ({post.IgMediaId}): {safe}");
                AuditLogged?.Invoke(new AuditEntry
                {
                    Level = AuditLevel.Error,
                    Category = "Media",
                    AccountUsername = account.Username,
                    Message = $"Failed deleting media {post.IgMediaId}: {safe}"
                });
            }
        }
        return summary;
    }
}
