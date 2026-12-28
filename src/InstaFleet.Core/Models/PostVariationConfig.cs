namespace InstaFleet.Core.Models;

/// <summary>
/// Per-campaign creative variation settings so publishing the same core video/image
/// across 100-500 accounts produces distinct captions, hashtags, overlay themes,
/// headings, CTAs, logo corners, optional subtle visual tweaks, and jittered timing.
/// </summary>
public sealed class PostVariationConfig
{
    public bool Enabled { get; set; }

    /// <summary>Rotate through 8 curated dark-theme border/accent palettes per account.</summary>
    public bool AutoRotateOverlayThemes { get; set; } = true;

    /// <summary>Alternate between FramedBorder and FloatOverVideo across accounts.</summary>
    public bool RotateOverlayLayout { get; set; }

    /// <summary>Rotate custom logo/watermark corner across TopRight/TopLeft/BottomRight/BottomLeft.</summary>
    public bool RotateLogoCorner { get; set; } = true;

    /// <summary>Optional newline- or '|'-separated top headings (supports {handle}, {name}, {group}).</summary>
    public string HeadingVariants { get; set; } = string.Empty;

    /// <summary>Optional newline- or '|'-separated Follow/CTA button texts.</summary>
    public string CtaVariants { get; set; } = string.Empty;

    /// <summary>Optional multiple full caption templates separated by a line containing '---'.</summary>
    public string CaptionVariants { get; set; } = string.Empty;

    /// <summary>Optional hashtag sets (one set per line), rotated deterministically per account.</summary>
    public string HashtagPools { get; set; } = string.Empty;

    /// <summary>Deterministically shuffle hashtag order per account.</summary>
    public bool AutoShuffleHashtags { get; set; } = true;

    /// <summary>
    /// Optional subtle FFmpeg visual variation (tiny crop/zoom 0-3% and gentle brightness/contrast/saturation nudge)
    /// when baking videos with FFmpeg so frames look visually distinct per branded profile.
    /// </summary>
    public bool EnableVideoVisualVariants { get; set; }

    /// <summary>Optional max stagger seconds for randomized [StaggerSeconds..StaggerMaxSeconds] pacing.</summary>
    public int StaggerMaxSeconds { get; set; }

    /// <summary>Shuffle account execution order deterministically for the campaign.</summary>
    public bool ShuffleAccountOrder { get; set; } = true;

    /// <summary>Seed controlling variation assignment (deterministic across retries/restarts).</summary>
    public int VariantSeed { get; set; } = 1;

    public PostVariationConfig Clone() => new()
    {
        Enabled = Enabled,
        AutoRotateOverlayThemes = AutoRotateOverlayThemes,
        RotateOverlayLayout = RotateOverlayLayout,
        RotateLogoCorner = RotateLogoCorner,
        HeadingVariants = HeadingVariants,
        CtaVariants = CtaVariants,
        CaptionVariants = CaptionVariants,
        HashtagPools = HashtagPools,
        AutoShuffleHashtags = AutoShuffleHashtags,
        EnableVideoVisualVariants = EnableVideoVisualVariants,
        StaggerMaxSeconds = StaggerMaxSeconds,
        ShuffleAccountOrder = ShuffleAccountOrder,
        VariantSeed = VariantSeed
    };
}
