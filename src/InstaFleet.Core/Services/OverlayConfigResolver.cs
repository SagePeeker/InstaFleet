using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class OverlayValidationResult
{
    public bool IsValid { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
}

public static class OverlayConfigResolver
{
    public static ResolvedOverlay? Resolve(
        OverlayConfig? globalOverlay,
        bool useAccountOverrides,
        InstagramAccount account,
        int index,
        string? sourceMediaHash = null,
        PostVariationConfig? variations = null)
    {
        OverlayConfig? chosen = null;
        var sourceLabel = "Global";

        if (useAccountOverrides && account.OverlayOverride is not null)
        {
            chosen = account.OverlayOverride;
            sourceLabel = "Account Override";
        }
        else if (globalOverlay is not null)
        {
            chosen = globalOverlay;
            sourceLabel = "Global";
        }

        if (chosen is null || !chosen.Enabled)
            return null;

        var videoFilterExtra = string.Empty;
        if (variations is { Enabled: true })
        {
            var (varied, varLabel) = PostVariationEngine.ApplyOverlayVariation(chosen, variations, account, index);
            chosen = varied;
            if (!string.IsNullOrEmpty(varLabel))
                sourceLabel = $"{sourceLabel} • {varLabel}";
            videoFilterExtra = PostVariationEngine.BuildVideoFilterExtra(variations, account.Id, index);
        }

        var heading = CaptionTemplateEngine.Render(chosen.HeadingText, account, index).Trim();
        var accountLabel = chosen.ShowAccountBar
            ? CaptionTemplateEngine.Render(chosen.AccountLabelTemplate, account, index).Trim()
            : string.Empty;
        var cta = chosen.ShowFollowCta
            ? CaptionTemplateEngine.Render(chosen.FollowCtaText, account, index).Trim()
            : string.Empty;

        var imgPath = chosen.CustomOverlayImagePath?.Trim().Trim('"') ?? string.Empty;
        string? imgStamp = null;
        if (!string.IsNullOrEmpty(imgPath) && File.Exists(imgPath))
        {
            var fi = new FileInfo(imgPath);
            imgStamp = $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}";
        }

        var resolved = new ResolvedOverlay
        {
            Enabled = true,
            LayoutMode = chosen.LayoutMode,
            SourceLabel = sourceLabel,
            AccountUsername = account.Username,
            AccountDisplayName = string.IsNullOrWhiteSpace(account.DisplayName) ? account.Username : account.DisplayName,
            HeadingText = heading,
            ShowAccountBar = chosen.ShowAccountBar && !string.IsNullOrWhiteSpace(accountLabel),
            AccountLabelText = accountLabel,
            ShowFollowCta = chosen.ShowFollowCta && !string.IsNullOrWhiteSpace(cta),
            FollowCtaText = cta,
            CustomOverlayImagePath = imgPath,
            CustomImageFullFrame = chosen.CustomImageFullFrame,
            CustomImageCorner = chosen.CustomImageCorner,
            CustomImageOpacity = Math.Clamp(chosen.CustomImageOpacity, 0.05, 1.0),
            CustomLogoSizePx = Math.Clamp(chosen.CustomLogoSizePx, 36, 640),
            FrameBackgroundHex = NormalizeHex(chosen.FrameBackgroundHex, "#0D1117", allowAlpha: false),
            FrameBorderColorHex = NormalizeHex(chosen.FrameBorderColorHex, "#E1306C", allowAlpha: false),
            FrameBorderThicknessPx = Math.Clamp(chosen.FrameBorderThicknessPx, 0, 24),
            AccentColorHex = NormalizeHex(chosen.AccentColorHex, "#E1306C", allowAlpha: false),
            TextColorHex = NormalizeHex(chosen.TextColorHex, "#FFFFFF", allowAlpha: false),
            BadgeBgColorHex = NormalizeHex(chosen.BadgeBgColorHex, "#CC111622", allowAlpha: true),
            FramePaddingPx = Math.Clamp(chosen.FramePaddingPx, 0, 240),
            HeadingFontSize = Math.Clamp(chosen.HeadingFontSize, 18, 120),
            CtaFontSize = Math.Clamp(chosen.CtaFontSize, 14, 90),
            TopSafeAreaPx = Math.Clamp(chosen.TopSafeAreaPx, 40, 560),
            BottomSafeAreaPx = Math.Clamp(chosen.BottomSafeAreaPx, 40, 560),
            CanvasWidth = ResolvedOverlay.MakeEven(Math.Clamp(chosen.CanvasWidth, 360, 2160)),
            CanvasHeight = ResolvedOverlay.MakeEven(Math.Clamp(chosen.CanvasHeight, 360, 2160)),
            VideoFilterExtra = videoFilterExtra
        };

        return new ResolvedOverlay
        {
            Enabled = resolved.Enabled,
            LayoutMode = resolved.LayoutMode,
            SourceLabel = resolved.SourceLabel,
            AccountUsername = resolved.AccountUsername,
            AccountDisplayName = resolved.AccountDisplayName,
            HeadingText = resolved.HeadingText,
            ShowAccountBar = resolved.ShowAccountBar,
            AccountLabelText = resolved.AccountLabelText,
            ShowFollowCta = resolved.ShowFollowCta,
            FollowCtaText = resolved.FollowCtaText,
            CustomOverlayImagePath = resolved.CustomOverlayImagePath,
            CustomImageFullFrame = resolved.CustomImageFullFrame,
            CustomImageCorner = resolved.CustomImageCorner,
            CustomImageOpacity = resolved.CustomImageOpacity,
            CustomLogoSizePx = resolved.CustomLogoSizePx,
            FrameBackgroundHex = resolved.FrameBackgroundHex,
            FrameBorderColorHex = resolved.FrameBorderColorHex,
            FrameBorderThicknessPx = resolved.FrameBorderThicknessPx,
            AccentColorHex = resolved.AccentColorHex,
            TextColorHex = resolved.TextColorHex,
            BadgeBgColorHex = resolved.BadgeBgColorHex,
            FramePaddingPx = resolved.FramePaddingPx,
            HeadingFontSize = resolved.HeadingFontSize,
            CtaFontSize = resolved.CtaFontSize,
            TopSafeAreaPx = resolved.TopSafeAreaPx,
            BottomSafeAreaPx = resolved.BottomSafeAreaPx,
            CanvasWidth = resolved.CanvasWidth,
            CanvasHeight = resolved.CanvasHeight,
            VideoFilterExtra = resolved.VideoFilterExtra,
            Fingerprint = ResolvedOverlay.ComputeFingerprint(resolved, sourceMediaHash, imgStamp)
        };
    }

    public static OverlayValidationResult Validate(OverlayConfig? config)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (config is null || !config.Enabled)
            return new OverlayValidationResult { IsValid = true };

        var hasAnyElement = !string.IsNullOrWhiteSpace(config.HeadingText)
                            || config.ShowAccountBar
                            || config.ShowFollowCta
                            || !string.IsNullOrWhiteSpace(config.CustomOverlayImagePath)
                            || config.LayoutMode == OverlayLayoutMode.FramedBorder;
        if (!hasAnyElement)
            warnings.Add("Overlay is enabled, but no heading, CTA, account bar, frame, or image is active.");

        if (!string.IsNullOrWhiteSpace(config.CustomOverlayImagePath))
        {
            var path = config.CustomOverlayImagePath.Trim().Trim('"');
            if (!File.Exists(path))
                errors.Add($"Custom overlay image not found: {path}");
            else
            {
                var ext = Path.GetExtension(path);
                if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"Custom overlay image must be .png, .jpg, or .jpeg (found '{ext}').");
                }
                else if (config.CustomImageFullFrame && !string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add("Full-frame overlays should be transparent .png files so the video stays visible underneath.");
                }
            }
        }

        if (config.HeadingText.Length > 120)
            warnings.Add("Heading text is over 120 characters; shorter headings look sharper on mobile Reels.");

        if (!IsValidHex(config.FrameBackgroundHex))
            warnings.Add($"Invalid Frame Background color '{config.FrameBackgroundHex}' — defaulting to #0D1117.");
        if (!IsValidHex(config.AccentColorHex))
            warnings.Add($"Invalid Accent color '{config.AccentColorHex}' — defaulting to #E1306C.");

        return new OverlayValidationResult
        {
            IsValid = errors.Count == 0,
            Errors = errors,
            Warnings = warnings
        };
    }

    public static string NormalizeHex(string? hex, string fallback, bool allowAlpha)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 6 && clean.All(Uri.IsHexDigit))
            return "#" + clean.ToUpperInvariant();
        if (allowAlpha && clean.Length == 8 && clean.All(Uri.IsHexDigit))
            return "#" + clean.ToUpperInvariant();
        return fallback;
    }

    public static bool IsValidHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        return (clean.Length is 6 or 8) && clean.All(Uri.IsHexDigit);
    }

    public static string ToFfmpegRgbHex(string? hex, string fallback = "0D1117")
    {
        var norm = NormalizeHex(hex, "#" + fallback, allowAlpha: false);
        return "0x" + norm.TrimStart('#');
    }
}
