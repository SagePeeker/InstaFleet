using System.Diagnostics;
using System.Text;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class BakedOverlayResult
{
    public string OverlayPngPath { get; init; } = string.Empty;
    public string OutputMediaPath { get; init; } = string.Empty;
    public bool UsedFfmpeg { get; init; }
}

public interface IOverlayMediaBaker
{
    Task<string> RenderOverlayPngAsync(ResolvedOverlay overlay, string outputPngPath, CancellationToken ct);
    Task<BakedOverlayResult> BakeOverlayAsync(
        string sourceMediaPath,
        MediaKind mediaKind,
        ResolvedOverlay overlay,
        string cacheDirectory,
        string? configuredFfmpegPath,
        bool dryRunOnly,
        CancellationToken ct);
}

public static class VideoOverlayCompositor
{
    public static string DefaultCacheDirectory =>
        Path.Combine(
            Path.GetDirectoryName(AtomicJsonStore.DefaultStatePath) ?? Path.GetTempPath(),
            "overlay_cache");

    public static string? FindFfmpegExecutable(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var trimmed = configuredPath.Trim().Trim('"');
            if (File.Exists(trimmed)) return trimmed;
        }

        // Check PATH first.
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(dir, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
            if (File.Exists(candidate)) return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            string[] common =
            [
                @"C:\ffmpeg\bin\ffmpeg.exe",
                @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
                @"C:\ProgramData\chocolatey\bin\ffmpeg.exe"
            ];
            foreach (var c in common)
                if (File.Exists(c)) return c;

            // Search WinGet Gyan.FFmpeg package dir if installed.
            var wingetDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(wingetDir))
            {
                try
                {
                    var match = Directory.EnumerateFiles(wingetDir, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
                    if (match is not null) return match;
                }
                catch { }
            }
        }

        return null;
    }

    public static List<string> BuildFfmpegArguments(
        string sourceVideoPath,
        string overlayPngPath,
        string outputVideoPath,
        ResolvedOverlay overlay)
    {
        var w = ResolvedOverlay.MakeEven(overlay.CanvasWidth);
        var h = ResolvedOverlay.MakeEven(overlay.CanvasHeight);
        var bgHex = OverlayConfigResolver.ToFfmpegRgbHex(overlay.FrameBackgroundHex);

        var extra = string.IsNullOrWhiteSpace(overlay.VideoFilterExtra)
            ? string.Empty
            : "," + overlay.VideoFilterExtra.Trim().Trim(',');

        string filter;
        if (overlay.LayoutMode == OverlayLayoutMode.FramedBorder)
        {
            var box = overlay.ComputeInnerVideoRect();
            filter =
                $"color=c={bgHex}:s={w}x{h}:r=30[bg];" +
                $"[0:v]scale={box.Width}:{box.Height}:force_original_aspect_ratio=decrease{extra}[vid];" +
                $"[bg][vid]overlay={box.X}+({box.Width}-overlay_w)/2:{box.Y}+({box.Height}-overlay_h)/2:shortest=1[framed];" +
                $"[1:v]scale={w}:{h}[ov];" +
                $"[framed][ov]overlay=0:0:format=auto,format=yuv420p[out]";
        }
        else
        {
            filter =
                $"[0:v]scale={w}:{h}:force_original_aspect_ratio=decrease{extra},pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:color={bgHex}[base];" +
                $"[1:v]scale={w}:{h}[ov];" +
                $"[base][ov]overlay=0:0:format=auto,format=yuv420p[out]";
        }

        return
        [
            "-y",
            "-hide_banner",
            "-loglevel", "error",
            "-i", sourceVideoPath,
            "-i", overlayPngPath,
            "-filter_complex", filter,
            "-map", "[out]",
            "-map", "0:a?",
            "-c:v", "libx264",
            "-preset", "veryfast",
            "-crf", "21",
            "-pix_fmt", "yuv420p",
            "-c:a", "aac",
            "-b:a", "128k",
            "-movflags", "+faststart",
            "-shortest",
            outputVideoPath
        ];
    }

    public static async Task CompositeVideoAsync(
        string ffmpegExe,
        string sourceVideoPath,
        string overlayPngPath,
        string outputVideoPath,
        ResolvedOverlay overlay,
        CancellationToken ct)
    {
        if (!File.Exists(ffmpegExe))
            throw new GatewayException($"FFmpeg executable not found at '{ffmpegExe}'.");
        if (!File.Exists(sourceVideoPath))
            throw new GatewayException($"Source video not found: '{sourceVideoPath}'.");
        if (!File.Exists(overlayPngPath))
            throw new GatewayException($"Rendered overlay PNG not found: '{overlayPngPath}'.");

        var dir = Path.GetDirectoryName(outputVideoPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tempOutput = outputVideoPath + ".rendering.mp4";
        var args = BuildFfmpegArguments(sourceVideoPath, overlayPngPath, tempOutput, overlay);

        var psi = new ProcessStartInfo(ffmpegExe)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        var stderr = new StringBuilder();
        using var proc = new Process { StartInfo = psi };
        proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };

        if (!proc.Start())
            throw new GatewayException("Failed to start FFmpeg process.");

        proc.BeginErrorReadLine();
        try
        {
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            try { if (File.Exists(tempOutput)) File.Delete(tempOutput); } catch { }
            throw;
        }

        if (proc.ExitCode != 0 || !File.Exists(tempOutput) || new FileInfo(tempOutput).Length == 0)
        {
            try { if (File.Exists(tempOutput)) File.Delete(tempOutput); } catch { }
            var errText = stderr.ToString().Trim();
            throw new GatewayException(
                $"FFmpeg overlay render failed (exit {proc.ExitCode}): {(string.IsNullOrWhiteSpace(errText) ? "unknown error" : errText)}");
        }

        File.Move(tempOutput, outputVideoPath, overwrite: true);
    }
}
