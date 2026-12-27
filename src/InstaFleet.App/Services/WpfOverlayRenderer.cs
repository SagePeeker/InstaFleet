using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InstaFleet.Core.Models;
using InstaFleet.Core.Services;

namespace InstaFleet.App.Services;

/// <summary>
/// Pure native WPF WYSIWYG overlay renderer (zero external packages).
/// Renders the exact same transparent PNG used by FFmpeg for videos, bakes JPGs for image posts,
/// and produces frozen preview Bitmaps for the live Overlay Studio and Per-Account Override dialogs.
/// </summary>
public sealed class WpfOverlayRenderer : IOverlayMediaBaker
{
    private static readonly Typeface HeadingTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface UiTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public async Task<string> RenderOverlayPngAsync(ResolvedOverlay overlay, string outputPngPath, CancellationToken ct)
    {
        return await RunOnStaAsync(() =>
        {
            ct.ThrowIfCancellationRequested();
            var dir = Path.GetDirectoryName(outputPngPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var bmp = RenderOverlayBitmapInternal(overlay, includePreviewVideoBackdrop: false, sourceImagePath: null);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            var tmp = outputPngPath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(fs);
            }
            File.Move(tmp, outputPngPath, overwrite: true);
            return outputPngPath;
        }, ct).ConfigureAwait(false);
    }

    public async Task<BakedOverlayResult> BakeOverlayAsync(
        string sourceMediaPath,
        MediaKind mediaKind,
        ResolvedOverlay overlay,
        string cacheDirectory,
        string? configuredFfmpegPath,
        bool dryRunOnly,
        CancellationToken ct)
    {
        Directory.CreateDirectory(cacheDirectory);
        var safeName = SanitizeFileName(overlay.AccountUsername);
        var pngPath = Path.Combine(cacheDirectory, $"ov_{safeName}_{overlay.Fingerprint}.png");

        // Reuse cached PNG if already rendered for this exact config fingerprint.
        if (!File.Exists(pngPath) || new FileInfo(pngPath).Length == 0)
        {
            await RenderOverlayPngAsync(overlay, pngPath, ct).ConfigureAwait(false);
        }

        if (dryRunOnly)
        {
            return new BakedOverlayResult
            {
                OverlayPngPath = pngPath,
                OutputMediaPath = sourceMediaPath,
                UsedFfmpeg = false
            };
        }

        if (mediaKind == MediaKind.Image)
        {
            var jpgOut = Path.Combine(cacheDirectory, $"img_{safeName}_{overlay.Fingerprint}.jpg");
            if (!File.Exists(jpgOut) || new FileInfo(jpgOut).Length == 0)
            {
                await RunOnStaAsync(() =>
                {
                    ct.ThrowIfCancellationRequested();
                    var bmp = RenderOverlayBitmapInternal(overlay, includePreviewVideoBackdrop: false, sourceImagePath: sourceMediaPath);
                    var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
                    encoder.Frames.Add(BitmapFrame.Create(bmp));
                    var tmp = jpgOut + ".tmp";
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        encoder.Save(fs);
                    }
                    File.Move(tmp, jpgOut, overwrite: true);
                    return jpgOut;
                }, ct).ConfigureAwait(false);
            }

            return new BakedOverlayResult
            {
                OverlayPngPath = pngPath,
                OutputMediaPath = jpgOut,
                UsedFfmpeg = false
            };
        }

        // Video / Reel / Story requires FFmpeg to composite the crisp WPF PNG onto the video stream.
        var ffmpeg = VideoOverlayCompositor.FindFfmpegExecutable(configuredFfmpegPath);
        if (ffmpeg is null)
        {
            throw new GatewayException(
                "FFmpeg is required to burn overlays onto videos. Install it via 'winget install Gyan.FFmpeg' or set FFmpeg path in Settings & Logs. (Your overlay PNG preview was generated cleanly.)");
        }

        var mp4Out = Path.Combine(cacheDirectory, $"vid_{safeName}_{overlay.Fingerprint}.mp4");
        if (!File.Exists(mp4Out) || new FileInfo(mp4Out).Length == 0)
        {
            await VideoOverlayCompositor.CompositeVideoAsync(ffmpeg, sourceMediaPath, pngPath, mp4Out, overlay, ct).ConfigureAwait(false);
        }

        return new BakedOverlayResult
        {
            OverlayPngPath = pngPath,
            OutputMediaPath = mp4Out,
            UsedFfmpeg = true
        };
    }

    /// <summary>
    /// Synchronously renders a scaled-down frozen preview BitmapSource on the caller's UI thread.
    /// </summary>
    public static BitmapSource RenderPreviewBitmap(ResolvedOverlay overlay, int previewWidth = 270)
    {
        var scale = Math.Clamp((double)previewWidth / Math.Max(1, overlay.CanvasWidth), 0.1, 1.0);
        return RenderOverlayBitmapInternal(overlay, includePreviewVideoBackdrop: true, sourceImagePath: null, scale: scale);
    }

    private static RenderTargetBitmap RenderOverlayBitmapInternal(
        ResolvedOverlay ov,
        bool includePreviewVideoBackdrop,
        string? sourceImagePath,
        double scale = 1.0)
    {
        var w = ResolvedOverlay.MakeEven(ov.CanvasWidth);
        var h = ResolvedOverlay.MakeEven(ov.CanvasHeight);
        var rw = Math.Max(2, (int)Math.Round(w * scale));
        var rh = Math.Max(2, (int)Math.Round(h * scale));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            var fullRect = new Rect(0, 0, w, h);
            var inner = ov.ComputeInnerVideoRect();
            var innerRect = new Rect(inner.X, inner.Y, inner.Width, inner.Height);

            var bgBrush = CreateBrush(ov.FrameBackgroundHex, Color.FromRgb(0x0D, 0x11, 0x17));
            var borderBrush = CreateBrush(ov.FrameBorderColorHex, Color.FromRgb(0xE1, 0x30, 0x6C));
            var accentBrush = CreateBrush(ov.AccentColorHex, Color.FromRgb(0xE1, 0x30, 0x6C));
            var textBrush = CreateBrush(ov.TextColorHex, Colors.White);
            var badgeBgBrush = CreateBrush(ov.BadgeBgColorHex, Color.FromArgb(0xCC, 0x11, 0x16, 0x22));

            // 1. Background / Frame cutout
            if (ov.LayoutMode == OverlayLayoutMode.FramedBorder)
            {
                if (!includePreviewVideoBackdrop && string.IsNullOrEmpty(sourceImagePath))
                {
                    // Transparent hole where video sits underneath (even with solid frame bars around it).
                    var frameGeom = new CombinedGeometry(
                        GeometryCombineMode.Exclude,
                        new RectangleGeometry(fullRect),
                        new RectangleGeometry(innerRect, 18, 18));
                    frameGeom.Freeze();
                    dc.DrawGeometry(bgBrush, null, frameGeom);
                }
                else
                {
                    dc.DrawRectangle(bgBrush, null, fullRect);
                }
            }
            else if (includePreviewVideoBackdrop)
            {
                dc.DrawRectangle(bgBrush, null, fullRect);
            }

            // 2. Preview placeholder OR actual image post source inside innerRect
            if (!string.IsNullOrEmpty(sourceImagePath) && File.Exists(sourceImagePath))
            {
                var src = LoadBitmapFrozen(sourceImagePath);
                if (src is not null)
                {
                    dc.PushClip(new RectangleGeometry(innerRect, ov.LayoutMode == OverlayLayoutMode.FramedBorder ? 18 : 0, ov.LayoutMode == OverlayLayoutMode.FramedBorder ? 18 : 0));
                    DrawImageUniform(dc, src, innerRect, fillCover: ov.LayoutMode == OverlayLayoutMode.FloatOverVideo);
                    dc.Pop();
                }
            }
            else if (includePreviewVideoBackdrop)
            {
                var previewGrad = new LinearGradientBrush(
                    Color.FromRgb(0x1B, 0x22, 0x34),
                    Color.FromRgb(0x2D, 0x1B, 0x36),
                    new Point(0, 0), new Point(1, 1));
                previewGrad.Freeze();
                dc.DrawRoundedRectangle(previewGrad, null, innerRect, ov.LayoutMode == OverlayLayoutMode.FramedBorder ? 18 : 0, ov.LayoutMode == OverlayLayoutMode.FramedBorder ? 18 : 0);

                // Subtle play icon & label in center so user immediately sees where the video plays.
                var cx = innerRect.X + innerRect.Width / 2;
                var cy = innerRect.Y + innerRect.Height / 2;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), new Pen(new SolidColorBrush(Color.FromArgb(0x88, 255, 255, 255)), 3), new Point(cx, cy), 56, 56);
                var playFt = new FormattedText("▶", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, HeadingTypeface, 44, new SolidColorBrush(Color.FromArgb(0xDD, 255, 255, 255)), 1.0);
                dc.DrawText(playFt, new Point(cx - playFt.Width / 2 + 4, cy - playFt.Height / 2));
                var vLabel = new FormattedText("VIDEO AREA", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, 24, new SolidColorBrush(Color.FromArgb(0xAA, 255, 255, 255)), 1.0);
                dc.DrawText(vLabel, new Point(cx - vLabel.Width / 2, cy + 72));
            }

            // 3. Border ring around the video window (FramedBorder mode)
            if (ov.LayoutMode == OverlayLayoutMode.FramedBorder && ov.FrameBorderThicknessPx > 0)
            {
                var borderPen = new Pen(borderBrush, ov.FrameBorderThicknessPx);
                borderPen.Freeze();
                dc.DrawRoundedRectangle(null, borderPen, innerRect, 18, 18);
            }

            // 4. Optional full-frame transparent PNG overlay
            if (!string.IsNullOrEmpty(ov.CustomOverlayImagePath) && ov.CustomImageFullFrame && File.Exists(ov.CustomOverlayImagePath))
            {
                var custom = LoadBitmapFrozen(ov.CustomOverlayImagePath);
                if (custom is not null)
                {
                    dc.PushOpacity(ov.CustomImageOpacity);
                    dc.DrawImage(custom, fullRect);
                    dc.Pop();
                }
            }

            // 5. Top zone: Account bar + Heading text
            var topY = ov.LayoutMode == OverlayLayoutMode.FramedBorder ? 26.0 : 96.0;
            var maxTopArea = ov.LayoutMode == OverlayLayoutMode.FramedBorder ? Math.Max(60, innerRect.Top - 16) : h * 0.34;
            var curTopY = topY;

            if (ov.ShowAccountBar && !string.IsNullOrWhiteSpace(ov.AccountLabelText))
            {
                var acctText = MakeText(ov.AccountLabelText, 30, textBrush, w - 160, UiTypeface, 1);
                var pillW = Math.Min(w - 64, acctText.Width + 92);
                var pillH = Math.Max(54, acctText.Height + 22);
                var pillRect = new Rect((w - pillW) / 2, curTopY, pillW, pillH);

                var pillPen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)), 1.5);
                pillPen.Freeze();
                dc.DrawRoundedRectangle(badgeBgBrush, pillPen, pillRect, pillH / 2, pillH / 2);

                // Monogram avatar dot
                var dotR = pillH * 0.33;
                var dotCenter = new Point(pillRect.X + pillH * 0.52, pillRect.Y + pillH / 2);
                dc.DrawEllipse(accentBrush, null, dotCenter, dotR, dotR);
                var initial = ov.AccountUsername.Length > 0 ? char.ToUpperInvariant(ov.AccountUsername[0]).ToString() : "I";
                var initFt = MakeText(initial, 20, Brushes.White, 40, HeadingTypeface, 1);
                dc.DrawText(initFt, new Point(dotCenter.X - initFt.Width / 2, dotCenter.Y - initFt.Height / 2));

                dc.DrawText(acctText, new Point(pillRect.X + pillH * 0.98, pillRect.Y + (pillH - acctText.Height) / 2));
                curTopY += pillH + 14;
            }

            if (!string.IsNullOrWhiteSpace(ov.HeadingText))
            {
                var headSize = ov.HeadingFontSize;
                var maxTextW = w - 96;
                var headFt = MakeText(ov.HeadingText, headSize, textBrush, maxTextW, HeadingTypeface, 2);
                if (headFt.Height > Math.Max(70, maxTopArea - curTopY + topY))
                {
                    headSize = Math.Max(26, (int)(headSize * 0.72));
                    headFt = MakeText(ov.HeadingText, headSize, textBrush, maxTextW, HeadingTypeface, 2);
                }

                if (ov.LayoutMode == OverlayLayoutMode.FloatOverVideo)
                {
                    var boxW = Math.Min(w - 60, headFt.Width + 56);
                    var boxH = headFt.Height + 28;
                    var boxRect = new Rect((w - boxW) / 2, curTopY, boxW, boxH);
                    dc.DrawRoundedRectangle(badgeBgBrush, null, boxRect, 20, 20);
                    dc.DrawText(headFt, new Point((w - headFt.Width) / 2, boxRect.Y + 14));
                }
                else
                {
                    // Subtle text shadow for crisp legibility
                    var shadowFt = MakeText(ov.HeadingText, headSize, new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0)), maxTextW, HeadingTypeface, 2);
                    var textX = (w - headFt.Width) / 2;
                    var centeredY = curTopY + Math.Max(0, (innerRect.Top - curTopY - headFt.Height) / 2 - 6);
                    dc.DrawText(shadowFt, new Point(textX + 2, centeredY + 2));
                    dc.DrawText(headFt, new Point(textX, centeredY));
                }
            }

            // 6. Bottom zone: "Follow @handle" accent pill CTA
            if (ov.ShowFollowCta && !string.IsNullOrWhiteSpace(ov.FollowCtaText))
            {
                var ctaFt = MakeText(ov.FollowCtaText, ov.CtaFontSize, Brushes.White, w - 120, HeadingTypeface, 1);
                var pillW = Math.Min(w - 72, ctaFt.Width + 78);
                var pillH = Math.Max(70, ctaFt.Height + 30);
                double ctaY;
                if (ov.LayoutMode == OverlayLayoutMode.FramedBorder)
                {
                    var footerSpace = h - innerRect.Bottom;
                    ctaY = innerRect.Bottom + Math.Max(14, (footerSpace - pillH) / 2 - 12);
                }
                else
                {
                    ctaY = h - Math.Max(130, ov.BottomSafeAreaPx) - pillH;
                }
                var ctaRect = new Rect((w - pillW) / 2, Math.Clamp(ctaY, 0, h - pillH - 20), pillW, pillH);

                // Soft drop shadow
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), null,
                    new Rect(ctaRect.X, ctaRect.Y + 6, ctaRect.Width, ctaRect.Height), pillH / 2, pillH / 2);

                dc.DrawRoundedRectangle(accentBrush, null, ctaRect, pillH / 2, pillH / 2);
                dc.DrawText(ctaFt, new Point((w - ctaFt.Width) / 2, ctaRect.Y + (pillH - ctaFt.Height) / 2));
            }

            // 7. Optional corner logo / watermark PNG
            if (!string.IsNullOrEmpty(ov.CustomOverlayImagePath) && !ov.CustomImageFullFrame && File.Exists(ov.CustomOverlayImagePath))
            {
                var logo = LoadBitmapFrozen(ov.CustomOverlayImagePath);
                if (logo is not null)
                {
                    var size = Math.Clamp(ov.CustomLogoSizePx, 36, 520);
                    var aspect = logo.PixelHeight > 0 ? (double)logo.PixelWidth / logo.PixelHeight : 1.0;
                    var lw = aspect >= 1 ? size : size * aspect;
                    var lh = aspect >= 1 ? size / aspect : size;
                    const double margin = 36;
                    var lx = ov.CustomImageCorner is OverlayCorner.TopRight or OverlayCorner.BottomRight ? w - lw - margin : margin;
                    var ly = ov.CustomImageCorner is OverlayCorner.BottomLeft or OverlayCorner.BottomRight ? h - lh - margin : margin;
                    dc.PushOpacity(ov.CustomImageOpacity);
                    dc.DrawImage(logo, new Rect(lx, ly, lw, lh));
                    dc.Pop();
                }
            }

            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(rw, rh, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static FormattedText MakeText(string text, double size, Brush brush, double maxWidth, Typeface typeface, int maxLines)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            size,
            brush,
            1.0)
        {
            TextAlignment = TextAlignment.Left,
            MaxTextWidth = Math.Max(40, maxWidth),
            MaxLineCount = maxLines,
            Trimming = TextTrimming.CharacterEllipsis
        };
        return ft;
    }

    private static void DrawImageUniform(DrawingContext dc, BitmapSource src, Rect target, bool fillCover)
    {
        var sx = target.Width / Math.Max(1, src.PixelWidth);
        var sy = target.Height / Math.Max(1, src.PixelHeight);
        var scale = fillCover ? Math.Max(sx, sy) : Math.Min(sx, sy);
        var dw = src.PixelWidth * scale;
        var dh = src.PixelHeight * scale;
        var dx = target.X + (target.Width - dw) / 2;
        var dy = target.Y + (target.Height - dh) / 2;
        dc.DrawImage(src, new Rect(dx, dy, dw, dh));
    }

    private static BitmapImage? LoadBitmapFrozen(string path)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.UriSource = new Uri(path, UriKind.Absolute);
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    private static Brush CreateBrush(string hex, Color fallback)
    {
        try
        {
            var obj = ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(obj is Color c ? c : fallback);
            b.Freeze();
            return b;
        }
        catch
        {
            var b = new SolidColorBrush(fallback);
            b.Freeze();
            return b;
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
    }

    private static Task<T> RunOnStaAsync<T>(Func<T> action, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                tcs.SetResult(action());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
