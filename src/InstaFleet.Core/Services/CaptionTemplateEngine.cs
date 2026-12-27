using System.Text.RegularExpressions;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class CaptionValidationResult
{
    public bool IsValid { get; init; }
    public int CharacterCount { get; init; }
    public int HashtagCount { get; init; }
    public int MentionCount { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
}

public static partial class CaptionTemplateEngine
{
    public const int MaxCaptionLength = 2200;
    public const int MaxMentions = 20;
    public const int RecommendedMaxHashtags = 5;
    public const int HardMaxHashtags = 30;
    public const int MaxBioLength = 150;
    public const int MaxDisplayNameLength = 30;

    public static string Render(
        string? template,
        InstagramAccount account,
        int index,
        string? hashtags = null,
        string? authorUsername = null,
        DateTimeOffset? now = null)
    {
        var ts = now ?? DateTimeOffset.Now;
        var baseText = template ?? string.Empty;

        // Deterministic choice selection per account/index so retries produce the exact same caption.
        var expanded = ChoiceRegex().Replace(baseText, match =>
        {
            var options = match.Groups[1].Value.Split('|', StringSplitOptions.TrimEntries);
            if (options.Length == 0) return string.Empty;
            var seed = ComputeStableHash($"{account.Id}:{index}:{match.Index}");
            var pick = (int)(seed % (uint)options.Length);
            return options[pick];
        });

        expanded = expanded
            .Replace("{username}", account.Username, StringComparison.OrdinalIgnoreCase)
            .Replace("{handle}", account.Handle, StringComparison.OrdinalIgnoreCase)
            .Replace("{name}", string.IsNullOrWhiteSpace(account.DisplayName) ? account.Username : account.DisplayName, StringComparison.OrdinalIgnoreCase)
            .Replace("{display_name}", string.IsNullOrWhiteSpace(account.DisplayName) ? account.Username : account.DisplayName, StringComparison.OrdinalIgnoreCase)
            .Replace("{group}", account.Group, StringComparison.OrdinalIgnoreCase)
            .Replace("{tags}", account.Tags, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", ts.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", ts.ToString("HH:mm"), StringComparison.OrdinalIgnoreCase)
            .Replace("{index}", (index + 1).ToString(), StringComparison.OrdinalIgnoreCase);

        if (authorUsername is not null)
        {
            var cleanAuthor = authorUsername.TrimStart('@');
            expanded = expanded.Replace("{author}", $"@{cleanAuthor}", StringComparison.OrdinalIgnoreCase);
        }

        if (!string.IsNullOrWhiteSpace(hashtags))
        {
            var normalizedTags = hashtags.Trim();
            expanded = string.IsNullOrWhiteSpace(expanded)
                ? normalizedTags
                : $"{expanded.TrimEnd()}\n\n{normalizedTags}";
        }

        return expanded.Trim();
    }

    public static CaptionValidationResult Validate(string? caption)
    {
        var text = caption ?? string.Empty;
        var charCount = text.Length;
        var hashtags = HashtagRegex().Matches(text).Count;
        var mentions = MentionRegex().Matches(text).Count;
        var errors = new List<string>();
        var warnings = new List<string>();

        if (charCount > MaxCaptionLength)
            errors.Add($"Caption exceeds Instagram's {MaxCaptionLength}-character limit ({charCount} chars).");

        if (mentions > MaxMentions)
            errors.Add($"Caption has {mentions} @mentions (Instagram limit is {MaxMentions}).");

        if (hashtags > HardMaxHashtags)
            errors.Add($"Caption has {hashtags} hashtags (hard limit is {HardMaxHashtags}).");
        else if (hashtags > RecommendedMaxHashtags)
            warnings.Add($"Caption has {hashtags} hashtags; keeping it to ≤{RecommendedMaxHashtags} matches Instagram's quality guidance.");

        if (charCount > 125)
            warnings.Add("Only ~125 characters appear before the '...more' truncation in feeds.");

        return new CaptionValidationResult
        {
            IsValid = errors.Count == 0,
            CharacterCount = charCount,
            HashtagCount = hashtags,
            MentionCount = mentions,
            Errors = errors,
            Warnings = warnings
        };
    }

    private static uint ComputeStableHash(string value)
    {
        // FNV-1a 32-bit hash for deterministic choice rendering across restarts.
        uint hash = 2166136261;
        foreach (var ch in value)
        {
            hash ^= ch;
            hash *= 16777619;
        }
        return hash;
    }

    [GeneratedRegex(@"\{choice:([^{}]+)\}", RegexOptions.IgnoreCase)]
    private static partial Regex ChoiceRegex();

    [GeneratedRegex(@"(?<!\w)#[A-Za-z0-9_]+")]
    private static partial Regex HashtagRegex();

    [GeneratedRegex(@"(?<!\w)@[A-Za-z0-9._]+")]
    private static partial Regex MentionRegex();
}
