using System.Text.Json.Serialization;

namespace InstaFleet.Core.Models;

public sealed class CommentReplyRecord
{
    public string IgCommentId { get; set; } = string.Empty;
    public string AuthorUsername { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; }
    public bool IsHidden { get; set; }
}

public sealed class CommentRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string AccountId { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public string AccountGroup { get; set; } = string.Empty;
    public AccountMode Mode { get; set; } = AccountMode.Live;

    public string IgCommentId { get; set; } = string.Empty;
    public string IgMediaId { get; set; } = string.Empty;
    public string MediaCaptionSnippet { get; set; } = string.Empty;
    public string AuthorUsername { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public bool IsHidden { get; set; }
    public bool IsDeleted { get; set; }
    public int LikeCount { get; set; }
    public bool HasOwnerReply { get; set; }
    public string LastActionStatus { get; set; } = string.Empty;
    public List<CommentReplyRecord> Replies { get; set; } = [];

    [JsonIgnore]
    public bool IsSelected { get; set; }

    [JsonIgnore]
    public int ReplyCount => Replies.Count;
}
