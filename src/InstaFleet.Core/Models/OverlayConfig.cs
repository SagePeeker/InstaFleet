using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace InstaFleet.Core.Models;

public enum OverlayLayoutMode
{
    /// <summary>
    /// Video sits inside a padded 9:16 (or custom) canvas with border bars around it
    /// so heading/account name sit above and "Follow @handle" sits below without covering the video.
    /// </summary>
    FramedBorder,

    /// <summary>
    /// Semi-transparent badges, heading, account name, and/or custom PNG frame float directly over the video.
    /// </summary>
    FloatOverVideo
}

public enum OverlayCorner
{
    TopRight,
    TopLeft,
    BottomRight,
    BottomLeft
}

public sealed class OverlayConfig
{
    public bool Enabled { get; set; }
    public OverlayLayoutMode LayoutMode { get; set; } = OverlayLayoutMode.FramedBorder;

    public string HeadingText { get; set; } = string.Empty;
    public bool ShowAccountBar { get; set; } = true;
    public string AccountLabelTemplate { get; set; } = "{handle}";
    public bool ShowFollowCta { get; set; } = true;
    public string FollowCtaText { get; set; } = "Follow {handle}";

    /// <summary>
    /// Optional PNG/JPG image (logo, watermark, transparent frame, sticker).
    /// </summary>
    public string CustomOverlayImagePath { get; set; } = string.Empty;
    public bool CustomImageFullFrame { get; set; }
    public OverlayCorner CustomImageCorner { get; set; } = OverlayCorner.TopRight;
    public double CustomImageOpacity { get; set; } = 0.95;
    public int CustomLogoSizePx { get; set; } = 130;

    public string FrameBackgroundHex { get; set; } = "#0D1117";
    public string FrameBorderColorHex { get; set; } = "#E1306C";
    public int FrameBorderThicknessPx { get; set; } = 4;
    public string AccentColorHex { get; set; } = "#E1306C";
    public string TextColorHex { get; set; } = "#FFFFFF";
    public string BadgeBgColorHex { get; set; } = "#CC111622";

    public int FramePaddingPx { get; set; } = 36;
    public int HeadingFontSize { get; set; } = 50;
    public int CtaFontSize { get; set; } = 36;
    public int TopSafeAreaPx { get; set; } = 190;
    public int BottomSafeAreaPx { get; set; } = 210;
    public int CanvasWidth { get; set; } = 1080;
    public int CanvasHeight { get; set; } = 1920;

    public OverlayConfig Clone() => new()
    {
        Enabled = Enabled,
        LayoutMode = LayoutMode,
        HeadingText = HeadingText,
        ShowAccountBar = ShowAccountBar,
        AccountLabelTemplate = AccountLabelTemplate,
        ShowFollowCta = ShowFollowCta,
        FollowCtaText = FollowCtaText,
        CustomOverlayImagePath = CustomOverlayImagePath,
        CustomImageFullFrame = CustomImageFullFrame,
        CustomImageCorner = CustomImageCorner,
        CustomImageOpacity = CustomImageOpacity,
        CustomLogoSizePx = CustomLogoSizePx,
        FrameBackgroundHex = FrameBackgroundHex,
        FrameBorderColorHex = FrameBorderColorHex,
        FrameBorderThicknessPx = FrameBorderThicknessPx,
        AccentColorHex = AccentColorHex,
        TextColorHex = TextColorHex,
        BadgeBgColorHex = BadgeBgColorHex,
        FramePaddingPx = FramePaddingPx,
        HeadingFontSize = HeadingFontSize,
        CtaFontSize = CtaFontSize,
        TopSafeAreaPx = TopSafeAreaPx,
        BottomSafeAreaPx = BottomSafeAreaPx,
        CanvasWidth = CanvasWidth,
        CanvasHeight = CanvasHeight
    };
}

public sealed class ResolvedOverlay
{
    public bool Enabled { get; init; }
    public OverlayLayoutMode LayoutMode { get; init; }
    public string SourceLabel { get; init; } = "Global";
    public string AccountUsername { get; init; } = string.Empty;
    public string AccountDisplayName { get; init; } = string.Empty;

    public string HeadingText { get; init; } = string.Empty;
    public bool ShowAccountBar { get; init; }
    public string AccountLabelText { get; init; } = string.Empty;
    public bool ShowFollowCta { get; init; }
    public string FollowCtaText { get; init; } = string.Empty;

    public string CustomOverlayImagePath { get; init; } = string.Empty;
    public bool CustomImageFullFrame { get; init; }
    public OverlayCorner CustomImageCorner { get; init; }
    public double CustomImageOpacity { get; init; } = 0.95;
    public int CustomLogoSizePx { get; init; } = 130;

    public string FrameBackgroundHex { get; init; } = "#0D1117";
    public string FrameBorderColorHex { get; init; } = "#E1306C";
    public int FrameBorderThicknessPx { get; init; } = 4;
    public string AccentColorHex { get; init; } = "#E1306C";
    public string TextColorHex { get; init; } = "#FFFFFF";
    public string BadgeBgColorHex { get; init; } = "#CC111622";

    public int FramePaddingPx { get; init; } = 36;
    public int HeadingFontSize { get; init; } = 50;
    public int CtaFontSize { get; init; } = 36;
    public int TopSafeAreaPx { get; init; } = 190;
    public int BottomSafeAreaPx { get; init; } = 210;
    public int CanvasWidth { get; init; } = 1080;
    public int CanvasHeight { get; init; } = 1920;
    public string VideoFilterExtra { get; init; } = string.Empty;

    public string Fingerprint { get; init; } = string.Empty;

    public (int X, int Y, int Width, int Height) ComputeInnerVideoRect()
    {
        var w = MakeEven(Math.Clamp(CanvasWidth, 360, 2160));
        var h = MakeEven(Math.Clamp(CanvasHeight, 360, 2160));
        if (LayoutMode == OverlayLayoutMode.FloatOverVideo)
            return (0, 0, w, h);

        var pad = Math.Clamp(FramePaddingPx, 0, Math.Min(w / 4, 240));
        var top = Math.Clamp(TopSafeAreaPx, pad, h / 3);
        var bottom = Math.Clamp(BottomSafeAreaPx, pad, h / 3);

        var innerW = MakeEven(Math.Max(120, w - pad * 2));
        var innerH = MakeEven(Math.Max(120, h - top - bottom));
        var innerX = MakeEven((w - innerW) / 2);
        var innerY = MakeEven(top);
        return (innerX, innerY, innerW, innerH);
    }

    public static int MakeEven(int value) => value % 2 == 0 ? value : Math.Max(2, value - 1);

    public static string ComputeFingerprint(ResolvedOverlay ov, string? sourceMediaHash, string? customImgStamp)
    {
        var payload = JsonSerializer.Serialize(new
        {
            sourceMediaHash = sourceMediaHash ?? "",
            customImgStamp = customImgStamp ?? "",
            ov.LayoutMode,
            ov.HeadingText,
            ov.ShowAccountBar,
            ov.AccountLabelText,
            ov.ShowFollowCta,
            ov.FollowCtaText,
            ov.CustomOverlayImagePath,
            ov.CustomImageFullFrame,
            ov.CustomImageCorner,
            ov.CustomImageOpacity,
            ov.CustomLogoSizePx,
            ov.FrameBackgroundHex,
            ov.FrameBorderColorHex,
            ov.FrameBorderThicknessPx,
            ov.AccentColorHex,
            ov.TextColorHex,
            ov.BadgeBgColorHex,
            ov.FramePaddingPx,
            ov.HeadingFontSize,
            ov.CtaFontSize,
            ov.TopSafeAreaPx,
            ov.BottomSafeAreaPx,
            ov.CanvasWidth,
            ov.CanvasHeight,
            ov.VideoFilterExtra
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant()[..20];
    }
}
