using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class MediaValidationResult
{
    public bool IsValid { get; init; }
    public string NormalizedLocation { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public string Sha256Hex { get; init; } = string.Empty;
    public string DetectedFormat { get; init; } = string.Empty;
    public double? DurationSeconds { get; init; }
    public string? Resolution { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<string> Warnings { get; init; } = [];

    public string FileSizeDisplay => FormatBytes(FileSizeBytes);

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "—";
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }
}

public static class MediaValidator
{
    public const long MaxVideoBytes = 1024L * 1024L * 1024L; // 1 GB safety guard
    public const long MaxReelRecommendedBytes = 300L * 1024L * 1024L;
    public const long MaxImageBytes = 8L * 1024L * 1024L; // 8 MB Instagram image cap

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov" };
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png" };

    public static MediaValidationResult ValidateLocalFile(string? path, MediaKind mediaKind, bool computeHash = true)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(path))
            return new MediaValidationResult { IsValid = false, Errors = ["Choose a local video or image file."] };

        var trimmed = path.Trim().Trim('"');
        if (!File.Exists(trimmed))
            return new MediaValidationResult { IsValid = false, NormalizedLocation = trimmed, Errors = [$"File not found: {trimmed}"] };

        var info = new FileInfo(trimmed);
        if (info.Length <= 0)
            return new MediaValidationResult { IsValid = false, NormalizedLocation = trimmed, Errors = ["File is empty (0 bytes)."] };

        var ext = info.Extension;
        var expectsImage = mediaKind == MediaKind.Image;
        var format = "Unknown";

        if (expectsImage)
        {
            if (!ImageExtensions.Contains(ext))
                errors.Add($"Image posts expect .jpg/.jpeg/.png files (found '{ext}').");
            if (info.Length > MaxImageBytes)
                errors.Add($"Image size {MediaValidationResult.FormatBytes(info.Length)} exceeds Instagram's 8 MB cap.");
            format = DetectImageSignature(trimmed);
            if (format == "Unknown")
                errors.Add("File header does not match JPEG or PNG magic bytes.");
            else if (format == "PNG")
                warnings.Add("Instagram API officially prefers JPEG images; PNG may be rejected depending on API version.");
        }
        else
        {
            if (!VideoExtensions.Contains(ext))
                errors.Add($"Video/Reel/Story posts expect .mp4 or .mov files (found '{ext}').");
            if (info.Length > MaxVideoBytes)
                errors.Add($"Video size {MediaValidationResult.FormatBytes(info.Length)} exceeds the 1 GB safety limit.");
            else if (info.Length > MaxReelRecommendedBytes)
                warnings.Add($"Video is {MediaValidationResult.FormatBytes(info.Length)}. Large videos take longer and are more likely to time out across 100 accounts.");

            format = DetectMp4MovSignature(trimmed);
            if (format == "Unknown")
                errors.Add("File does not contain a valid MP4/MOV 'ftyp' container header.");
        }

        string hash = string.Empty;
        if (computeHash && errors.Count == 0 && info.Length <= MaxVideoBytes)
        {
            using var stream = File.OpenRead(trimmed);
            hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        double? duration = null;
        string? resolution = null;
        if (!expectsImage && errors.Count == 0)
        {
            TryProbeWithFfprobe(trimmed, out duration, out resolution, warnings);
            if (mediaKind == MediaKind.Reels && duration.HasValue)
            {
                if (duration.Value < 3)
                    warnings.Add($"Reel duration is {duration.Value:0.0}s (Instagram Reels require at least 3s).");
                else if (duration.Value > 900)
                    warnings.Add($"Reel duration is {duration.Value:0.0}s (exceeds 15 min Reels limit).");
            }
            if (mediaKind == MediaKind.Story && duration.HasValue && duration.Value > 60)
                warnings.Add($"Story video is {duration.Value:0.0}s (Stories clip/reject videos longer than 60s).");
        }

        return new MediaValidationResult
        {
            IsValid = errors.Count == 0,
            NormalizedLocation = trimmed,
            FileSizeBytes = info.Length,
            Sha256Hex = hash,
            DetectedFormat = format,
            DurationSeconds = duration,
            Resolution = resolution,
            Errors = errors,
            Warnings = warnings
        };
    }

    public static MediaValidationResult ValidatePublicUrl(string? url, MediaKind mediaKind)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(url))
            return new MediaValidationResult { IsValid = false, Errors = ["Enter a publicly accessible HTTPS media URL."] };

        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return new MediaValidationResult { IsValid = false, NormalizedLocation = trimmed, Errors = ["URL is malformed."] };

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            errors.Add("Meta's servers require an HTTPS URL (plain HTTP is rejected).");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            errors.Add("URL must not contain embedded username/password credentials.");

        if (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            errors.Add("Localhost/loopback URLs cannot be fetched by Meta's servers.");

        if (IPAddress.TryParse(uri.Host, out var ip) && IsPrivateOrReserved(ip))
            errors.Add($"Private or reserved IP address ({ip}) cannot be fetched by Meta's servers.");

        var lowerPath = uri.AbsolutePath.ToLowerInvariant();
        if (mediaKind == MediaKind.Image)
        {
            if (lowerPath.EndsWith(".mp4") || lowerPath.EndsWith(".mov"))
                warnings.Add("Media type is Image, but the URL ends with a video extension.");
        }
        else if (lowerPath.EndsWith(".jpg") || lowerPath.EndsWith(".jpeg") || lowerPath.EndsWith(".png"))
        {
            warnings.Add($"Media type is {mediaKind}, but the URL ends with an image extension.");
        }

        var urlHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trimmed))).ToLowerInvariant();
        return new MediaValidationResult
        {
            IsValid = errors.Count == 0,
            NormalizedLocation = trimmed,
            DetectedFormat = mediaKind == MediaKind.Image ? "HTTPS Image URL" : "HTTPS Video URL",
            Sha256Hex = urlHash,
            Errors = errors,
            Warnings = warnings
        };
    }

    private static string DetectMp4MovSignature(string path)
    {
        Span<byte> header = stackalloc byte[16];
        using var fs = File.OpenRead(path);
        var read = fs.Read(header);
        if (read < 12) return "Unknown";
        var box = Encoding.ASCII.GetString(header.Slice(4, 4));
        if (box != "ftyp") return "Unknown";
        var brand = Encoding.ASCII.GetString(header.Slice(8, 4)).Trim();
        return brand.StartsWith("qt", StringComparison.OrdinalIgnoreCase) ? "MOV (QuickTime)" : $"MP4 ({brand})";
    }

    private static string DetectImageSignature(string path)
    {
        Span<byte> header = stackalloc byte[8];
        using var fs = File.OpenRead(path);
        var read = fs.Read(header);
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return "JPEG";
        if (read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
            return "PNG";
        return "Unknown";
    }

    private static bool IsPrivateOrReserved(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] == 10
                   || b[0] == 127
                   || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                   || (b[0] == 192 && b[1] == 168)
                   || (b[0] == 169 && b[1] == 254)
                   || b[0] == 0;
        }
        return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast;
    }

    private static void TryProbeWithFfprobe(string path, out double? duration, out string? resolution, List<string> warnings)
    {
        duration = null;
        resolution = null;
        try
        {
            var psi = new ProcessStartInfo("ffprobe")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-select_streams");
            psi.ArgumentList.Add("v:0");
            psi.ArgumentList.Add("-show_entries");
            psi.ArgumentList.Add("stream=codec_name,width,height:format=duration");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("default=noprint_wrappers=1:nokey=1");
            psi.ArgumentList.Add(path);

            using var proc = Process.Start(psi);
            if (proc is null) return;
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(); } catch { }
                return;
            }
            if (proc.ExitCode != 0) return;

            var lines = proc.StandardOutput.ReadToEnd()
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length >= 3)
            {
                var codec = lines[0];
                resolution = $"{lines[1]}x{lines[2]} ({codec})";
                if (!string.Equals(codec, "h264", StringComparison.OrdinalIgnoreCase))
                    warnings.Add($"Video codec is '{codec}'. Meta strongly recommends H.264 video with AAC audio.");
            }
            if (lines.Length >= 4 && double.TryParse(lines[3], System.Globalization.CultureInfo.InvariantCulture, out var dur))
            {
                duration = dur;
            }
        }
        catch
        {
            // ffprobe is optional; silently skip when not installed.
        }
    }
}
