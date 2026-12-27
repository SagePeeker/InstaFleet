namespace InstaFleet.Core.Models;

/// <summary>
/// Shared editable draft metadata synced between Windows InstaFleet and Android InstaFleet.
/// Note: Official Meta Graph API makes live bios, published titles/captions, and native poll stickers read-only.
/// </summary>
public sealed class AccountDraftMeta
{
    public string BioDraft { get; set; } = string.Empty;
    public string TitleDraft { get; set; } = string.Empty;
    public string DefaultMentions { get; set; } = string.Empty;
    public string DefaultHashtags { get; set; } = string.Empty;
    public string PollQuestionDraft { get; set; } = string.Empty;
    public string PollOptionA { get; set; } = string.Empty;
    public string PollOptionB { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public AccountDraftMeta Clone() => new()
    {
        BioDraft = BioDraft,
        TitleDraft = TitleDraft,
        DefaultMentions = DefaultMentions,
        DefaultHashtags = DefaultHashtags,
        PollQuestionDraft = PollQuestionDraft,
        PollOptionA = PollOptionA,
        PollOptionB = PollOptionB,
        UpdatedAt = UpdatedAt
    };
}
