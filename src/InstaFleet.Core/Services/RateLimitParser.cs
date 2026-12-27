using System.Text.Json;

namespace InstaFleet.Core.Services;

public sealed class RateLimitSnapshot
{
    public int CallCountPercent { get; init; }
    public int TotalCpuTimePercent { get; init; }
    public int TotalTimePercent { get; init; }
    public int EstimatedMinutesToRegain { get; init; }

    public int MaxPercent => Math.Max(CallCountPercent, Math.Max(TotalCpuTimePercent, TotalTimePercent));
    public bool IsApproachingLimit => MaxPercent >= 75;
    public bool IsThrottled => MaxPercent >= 95 || EstimatedMinutesToRegain > 0;
}

public enum MetaErrorKind
{
    Permanent,
    Transient,
    RateLimit,
    QuotaExceeded,
    TokenExpired
}

public static class RateLimitParser
{
    public static RateLimitSnapshot ParseHeaders(IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers)
    {
        var maxCall = 0;
        var maxCpu = 0;
        var maxTime = 0;
        var maxRegain = 0;

        foreach (var header in headers)
        {
            if (string.Equals(header.Key, "X-App-Usage", StringComparison.OrdinalIgnoreCase))
            {
                var raw = header.Value.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        var root = doc.RootElement;
                        maxCall = Math.Max(maxCall, ReadInt(root, "call_count"));
                        maxCpu = Math.Max(maxCpu, ReadInt(root, "total_cputime"));
                        maxTime = Math.Max(maxTime, ReadInt(root, "total_time"));
                    }
                    catch { }
                }
            }
            else if (string.Equals(header.Key, "X-Business-Use-Case-Usage", StringComparison.OrdinalIgnoreCase))
            {
                var raw = header.Value.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var prop in doc.RootElement.EnumerateObject())
                            {
                                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                                foreach (var item in prop.Value.EnumerateArray())
                                {
                                    maxCall = Math.Max(maxCall, ReadInt(item, "call_count"));
                                    maxCpu = Math.Max(maxCpu, ReadInt(item, "total_cputime"));
                                    maxTime = Math.Max(maxTime, ReadInt(item, "total_time"));
                                    maxRegain = Math.Max(maxRegain, ReadInt(item, "estimated_time_to_regain_access"));
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
        }

        return new RateLimitSnapshot
        {
            CallCountPercent = maxCall,
            TotalCpuTimePercent = maxCpu,
            TotalTimePercent = maxTime,
            EstimatedMinutesToRegain = maxRegain
        };
    }

    public static MetaErrorKind ClassifyError(int? httpStatus, int? metaCode, int? metaSubcode)
    {
        if (metaSubcode == 2207042)
            return MetaErrorKind.QuotaExceeded;

        if (metaCode == 190 || metaSubcode is 463 or 467)
            return MetaErrorKind.TokenExpired;

        if (httpStatus == 429 || metaCode is 4 or 17 or 32 or 613 or 80000 or 80001 or 80002 or 80003 or 80004 or 80006 or 80008 or 80014)
            return MetaErrorKind.RateLimit;

        if (httpStatus is >= 500 or 408 || metaCode is 1 or 2 || metaSubcode is 2207001 or 2207003 or 2207027)
            return MetaErrorKind.Transient;

        return MetaErrorKind.Permanent;
    }

    public static TimeSpan ComputeBackoff(int attempt, MetaErrorKind kind, int? retryAfterSeconds = null, int? estimatedMinutes = null)
    {
        if (estimatedMinutes is > 0)
            return TimeSpan.FromSeconds(Math.Min(estimatedMinutes.Value * 60, 300));

        if (retryAfterSeconds is > 0)
            return TimeSpan.FromSeconds(Math.Min(retryAfterSeconds.Value, 120));

        var baseSeconds = kind == MetaErrorKind.RateLimit ? 12.0 : 3.0;
        var exp = baseSeconds * Math.Pow(2, Math.Clamp(attempt - 1, 0, 5));
        var jitter = Random.Shared.NextDouble() * 1.5;
        return TimeSpan.FromSeconds(Math.Min(exp + jitter, 120));
    }

    private static int ReadInt(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var val)) return 0;
        if (val.ValueKind == JsonValueKind.Number && val.TryGetInt32(out var i)) return i;
        if (val.ValueKind == JsonValueKind.Number && val.TryGetDouble(out var d)) return (int)Math.Round(d);
        return 0;
    }
}
