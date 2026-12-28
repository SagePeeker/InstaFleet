using System.Globalization;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed record OverlayPalette(
    string Name,
    string FrameBackgroundHex,
    string FrameBorderHex,
    string AccentHex,
    string TextHex,
    string BadgeBgHex);

public static class PostVariationEngine
{
    public static readonly IReadOnlyList<OverlayPalette> Palettes =
    [
        new("Midnight Pink", "#0D1117", "#E1306C", "#E1306C", "#FFFFFF", "#CC111622"),
        new("Cyber Cyan",    "#0B131C", "#22D3EE", "#0891B2", "#F0F9FF", "#CC0C1D2E"),
        new("Amber Gold",    "#16120B", "#F59E0B", "#D97706", "#FFFBEB", "#CC241C0E"),
        new("Emerald Pro",   "#0B1612", "#10B981", "#059669", "#ECFDF5", "#CC0E241C"),
        new("Royal Violet",  "#120D1C", "#A855F7", "#9333EA", "#FAF5FF", "#CC1D132E"),
        new("Crimson Pulse", "#170C0E", "#F43F5E", "#E11D48", "#FFF1F2", "#CC291217"),
        new("Slate Ice",     "#11151C", "#94A3B8", "#3B82F6", "#F8FAFC", "#CC161E2B"),
        new("Sunset Coral",  "#17100E", "#FB7185", "#EA580C", "#FFF7ED", "#CC291812")
    ];

    public static void ApplySmartPreset(PostVariationConfig cfg)
    {
        cfg.Enabled = true;
        cfg.AutoRotateOverlayThemes = true;
        cfg.RotateOverlayLayout = true;
        cfg.RotateLogoCorner = true;
        cfg.AutoShuffleHashtags = true;
        cfg.ShuffleAccountOrder = true;
        cfg.EnableVideoVisualVariants = true;
        cfg.HeadingVariants = string.Join(Environment.NewLine,
        [
            "WATCH TILL END",
            "DON'T MISS THIS",
            "WAIT FOR THE DROP",
            "MOST PEOPLE MISS THIS",
            "SAVE THIS FOR LATER",
            "PURE GOLD RIGHT HERE"
        ]);
        cfg.CtaVariants = string.Join(Environment.NewLine,
        [
            "Follow {handle}",
            "Tap + for daily drops",
            "More like this on {handle}",
            "Follow {handle} for more",
            "Join {handle} now"
        ]);
        if (string.IsNullOrWhiteSpace(cfg.CaptionVariants))
        {
            cfg.CaptionVariants = string.Join(Environment.NewLine,
            [
                "{choice:Wait for it|Watch closely|Stop scrolling} — {choice:what do you think?|drop your thoughts below!|tag someone who needs this!} {handle}",
                "---",
                "{choice:New drop today|Just posted this|Sharing this one} on {handle} {choice:🔥|✨|🚀}",
                "---",
                "{choice:Save this so you don't lose it|Here's one worth watching twice|Don't skip the ending} — {handle}"
            ]);
        }
        if (cfg.StaggerMaxSeconds < 30) cfg.StaggerMaxSeconds = 40;
    }

    public static List<string> SplitCaptionVariants(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        var normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var result = new List<string>();
        var current = new List<string>();

        foreach (var line in normalized.Split('\n'))
        {
            if (line.Trim() == "---")
            {
                var block = string.Join('\n', current).Trim();
                if (block.Length > 0) result.Add(block);
                current.Clear();
            }
            else
            {
                current.Add(line);
            }
        }

        var tail = string.Join('\n', current).Trim();
        if (tail.Length > 0) result.Add(tail);
        return result;
    }

    public static List<string> SplitLineOrPipe(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        return raw
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split(['\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .ToList();
    }

    public static List<string> SplitLines(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        return raw
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .ToList();
    }

    public static OverlayPalette PickPalette(string accountId, int index, int seed)
    {
        var h = StableHash($"pal:{seed}:{accountId}:{index}");
        return Palettes[(int)(h % (uint)Palettes.Count)];
    }

    public static string RenderVariedCaption(
        string baseTemplate,
        string baseHashtags,
        PostVariationConfig? variations,
        InstagramAccount account,
        int index,
        DateTimeOffset? now = null)
    {
        if (variations is null || !variations.Enabled)
            return CaptionTemplateEngine.Render(baseTemplate, account, index, baseHashtags, now: now);

        var capVariants = SplitCaptionVariants(variations.CaptionVariants);
        var chosenTemplate = baseTemplate ?? string.Empty;
        if (capVariants.Count > 0)
        {
            var pick = StableHash($"cap:{variations.VariantSeed}:{account.Id}:{index}") % (uint)capVariants.Count;
            chosenTemplate = capVariants[(int)pick];
        }

        var pools = SplitLines(variations.HashtagPools);
        var chosenTags = baseHashtags ?? string.Empty;
        if (pools.Count > 0)
        {
            var pick = StableHash($"ht:{variations.VariantSeed}:{account.Id}:{index}") % (uint)pools.Count;
            chosenTags = pools[(int)pick];
        }

        if (variations.AutoShuffleHashtags && !string.IsNullOrWhiteSpace(chosenTags))
        {
            var tags = chosenTags
                .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (tags.Count > 1)
            {
                // Deterministic Fisher-Yates shuffle per account + seed.
                var state = StableHash($"hts:{variations.VariantSeed}:{account.Id}:{index}");
                for (var i = tags.Count - 1; i > 0; i--)
                {
                    state = XorShift(state);
                    var j = (int)(state % (uint)(i + 1));
                    (tags[i], tags[j]) = (tags[j], tags[i]);
                }
                chosenTags = string.Join(' ', tags);
            }
        }

        return CaptionTemplateEngine.Render(chosenTemplate, account, index, chosenTags, now: now);
    }

    public static (OverlayConfig Config, string Summary) ApplyOverlayVariation(
        OverlayConfig baseOverlay,
        PostVariationConfig? variations,
        InstagramAccount account,
        int index)
    {
        var cloned = baseOverlay.Clone();
        if (variations is null || !variations.Enabled)
            return (cloned, string.Empty);

        var parts = new List<string>(4);

        if (variations.AutoRotateOverlayThemes)
        {
            var pal = PickPalette(account.Id, index, variations.VariantSeed);
            cloned.FrameBackgroundHex = pal.FrameBackgroundHex;
            cloned.FrameBorderColorHex = pal.FrameBorderHex;
            cloned.AccentColorHex = pal.AccentHex;
            cloned.TextColorHex = pal.TextHex;
            cloned.BadgeBgColorHex = pal.BadgeBgHex;
            parts.Add(pal.Name);
        }

        if (variations.RotateOverlayLayout)
        {
            var lay = (StableHash($"lay:{variations.VariantSeed}:{account.Id}:{index}") & 1) == 0
                ? OverlayLayoutMode.FramedBorder
                : OverlayLayoutMode.FloatOverVideo;
            cloned.LayoutMode = lay;
            parts.Add(lay == OverlayLayoutMode.FramedBorder ? "Framed" : "Float");
        }

        if (variations.RotateLogoCorner && !cloned.CustomImageFullFrame)
        {
            var cIdx = StableHash($"crn:{variations.VariantSeed}:{account.Id}:{index}") % 4;
            cloned.CustomImageCorner = (OverlayCorner)cIdx;
        }

        var headings = SplitLineOrPipe(variations.HeadingVariants);
        if (headings.Count > 0)
        {
            var pick = StableHash($"hdg:{variations.VariantSeed}:{account.Id}:{index}") % (uint)headings.Count;
            cloned.HeadingText = headings[(int)pick];
            parts.Add($"H#{(int)pick + 1}");
        }

        var ctas = SplitLineOrPipe(variations.CtaVariants);
        if (ctas.Count > 0)
        {
            var pick = StableHash($"cta:{variations.VariantSeed}:{account.Id}:{index}") % (uint)ctas.Count;
            cloned.FollowCtaText = ctas[(int)pick];
            cloned.ShowFollowCta = true;
            parts.Add($"C#{(int)pick + 1}");
        }

        if (variations.EnableVideoVisualVariants)
            parts.Add("VidVar");

        return (cloned, string.Join(" · ", parts));
    }

    public static string BuildVideoFilterExtra(PostVariationConfig? variations, string accountId, int index)
    {
        if (variations is null || !variations.Enabled || !variations.EnableVideoVisualVariants)
            return string.Empty;

        var s = StableHash($"vv:{variations.VariantSeed}:{accountId}:{index}");
        // Subtle creative look adjustments: brightness [-0.025, +0.025], contrast [0.97, 1.04], saturation [0.94, 1.08], zoom [1.00, 1.03]
        var brightness = ((int)(s % 11) - 5) * 0.005;
        s = XorShift(s);
        var contrast = 0.97 + (s % 8) * 0.01;
        s = XorShift(s);
        var saturation = 0.94 + (s % 15) * 0.01;
        s = XorShift(s);
        var zoom = 1.0 + (s % 4) * 0.01;

        var parts = new List<string>(2);
        if (zoom > 1.001)
        {
            var zStr = zoom.ToString("0.00", CultureInfo.InvariantCulture);
            parts.Add($"scale=ceil(iw*{zStr}/2)*2:ceil(ih*{zStr}/2)*2,crop=trunc(iw/{zStr}/2)*2:trunc(ih/{zStr}/2)*2");
        }
        parts.Add(string.Format(
            CultureInfo.InvariantCulture,
            "eq=brightness={0:0.000}:contrast={1:0.00}:saturation={2:0.00}",
            brightness, contrast, saturation));

        return string.Join(',', parts);
    }

    public static string BuildVariantSummary(PostVariationConfig? variations, InstagramAccount account, int index)
    {
        if (variations is null || !variations.Enabled)
            return "Base";

        var parts = new List<string>(4);
        if (variations.AutoRotateOverlayThemes)
            parts.Add(PickPalette(account.Id, index, variations.VariantSeed).Name);
        var caps = SplitCaptionVariants(variations.CaptionVariants);
        if (caps.Count > 0)
            parts.Add($"Cap#{(int)(StableHash($"cap:{variations.VariantSeed}:{account.Id}:{index}") % (uint)caps.Count) + 1}");
        var pools = SplitLines(variations.HashtagPools);
        if (pools.Count > 0)
            parts.Add($"Tag#{(int)(StableHash($"ht:{variations.VariantSeed}:{account.Id}:{index}") % (uint)pools.Count) + 1}");
        if (variations.EnableVideoVisualVariants)
            parts.Add("VidVar");
        return parts.Count == 0 ? "Custom" : string.Join(" · ", parts);
    }

    public static List<InstagramAccount> OrderAccounts(IReadOnlyList<InstagramAccount> accounts, PostVariationConfig? variations)
    {
        var list = accounts.ToList();
        if (variations is null || !variations.Enabled || !variations.ShuffleAccountOrder || list.Count <= 1)
            return list;

        var state = StableHash($"ord:{variations.VariantSeed}:{list.Count}");
        for (var i = list.Count - 1; i > 0; i--)
        {
            state = XorShift(state);
            var j = (int)(state % (uint)(i + 1));
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    public static int PickStaggerDelaySeconds(int minSeconds, int maxSeconds)
    {
        var min = Math.Clamp(minSeconds, 0, 3600);
        var max = Math.Clamp(maxSeconds, 0, 3600);
        if (max <= min) return min;
        return Random.Shared.Next(min, max + 1);
    }

    public static uint StableHash(string value)
    {
        uint hash = 2166136261;
        foreach (var ch in value)
        {
            hash ^= ch;
            hash *= 16777619;
        }
        return hash;
    }

    private static uint XorShift(uint x)
    {
        if (x == 0) x = 2463534242;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return x;
    }
}
