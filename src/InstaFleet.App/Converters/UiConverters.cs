using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using InstaFleet.Core.Models;

namespace InstaFleet.App.Converters;

public static class PaletteBrushes
{
    public static readonly Brush Green = Freeze("#2EA043");
    public static readonly Brush GreenBg = Freeze("#202EA043");
    public static readonly Brush Amber = Freeze("#D29922");
    public static readonly Brush AmberBg = Freeze("#24D29922");
    public static readonly Brush Red = Freeze("#F85149");
    public static readonly Brush RedBg = Freeze("#24F85149");
    public static readonly Brush Blue = Freeze("#58A6FF");
    public static readonly Brush BlueBg = Freeze("#2058A6FF");
    public static readonly Brush Pink = Freeze("#E1306C");
    public static readonly Brush PinkBg = Freeze("#24E1306C");
    public static readonly Brush Teal = Freeze("#2FB8A6");
    public static readonly Brush TealBg = Freeze("#202FB8A6");
    public static readonly Brush Muted = Freeze("#8B949E");
    public static readonly Brush MutedBg = Freeze("#248B949E");

    private static Brush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

public sealed class HealthToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AccountHealth h ? h switch
        {
            AccountHealth.Healthy => PaletteBrushes.Green,
            AccountHealth.TokenExpiring => PaletteBrushes.Amber,
            AccountHealth.RateLimited => PaletteBrushes.Amber,
            AccountHealth.NeedsReauth => PaletteBrushes.Red,
            AccountHealth.Error => PaletteBrushes.Red,
            _ => PaletteBrushes.Muted
        } : PaletteBrushes.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class HealthToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AccountHealth h ? h switch
        {
            AccountHealth.Healthy => PaletteBrushes.GreenBg,
            AccountHealth.TokenExpiring => PaletteBrushes.AmberBg,
            AccountHealth.RateLimited => PaletteBrushes.AmberBg,
            AccountHealth.NeedsReauth => PaletteBrushes.RedBg,
            AccountHealth.Error => PaletteBrushes.RedBg,
            _ => PaletteBrushes.MutedBg
        } : PaletteBrushes.MutedBg;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class JobStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is JobStatus s ? s switch
        {
            JobStatus.Published => PaletteBrushes.Green,
            JobStatus.Failed => PaletteBrushes.Red,
            JobStatus.Skipped => PaletteBrushes.Amber,
            JobStatus.Cancelled => PaletteBrushes.Muted,
            JobStatus.QuotaCheck or JobStatus.Initializing or JobStatus.Uploading or JobStatus.Processing or JobStatus.Publishing => PaletteBrushes.Blue,
            _ => PaletteBrushes.Muted
        } : PaletteBrushes.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class JobStatusToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is JobStatus s ? s switch
        {
            JobStatus.Published => PaletteBrushes.GreenBg,
            JobStatus.Failed => PaletteBrushes.RedBg,
            JobStatus.Skipped => PaletteBrushes.AmberBg,
            JobStatus.Cancelled => PaletteBrushes.MutedBg,
            JobStatus.QuotaCheck or JobStatus.Initializing or JobStatus.Uploading or JobStatus.Processing or JobStatus.Publishing => PaletteBrushes.BlueBg,
            _ => PaletteBrushes.MutedBg
        } : PaletteBrushes.MutedBg;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class CampaignStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is CampaignStatus s ? s switch
        {
            CampaignStatus.Running => PaletteBrushes.Blue,
            CampaignStatus.Completed => PaletteBrushes.Green,
            CampaignStatus.CompletedWithErrors => PaletteBrushes.Amber,
            CampaignStatus.Paused => PaletteBrushes.Amber,
            CampaignStatus.Cancelled => PaletteBrushes.Muted,
            _ => PaletteBrushes.Muted
        } : PaletteBrushes.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ModeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AccountMode m && m == AccountMode.Live ? PaletteBrushes.Green : PaletteBrushes.Teal;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ModeToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AccountMode m && m == AccountMode.Live ? PaletteBrushes.GreenBg : PaletteBrushes.TealBg;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class AuditLevelToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AuditLevel l ? l switch
        {
            AuditLevel.Success => PaletteBrushes.Green,
            AuditLevel.Warning => PaletteBrushes.Amber,
            AuditLevel.Error => PaletteBrushes.Red,
            _ => PaletteBrushes.Blue
        } : PaletteBrushes.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not Visibility.Visible;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var hasContent = value switch
        {
            null => false,
            string s => !string.IsNullOrWhiteSpace(s),
            _ => true
        };
        var invert = string.Equals(parameter as string, "invert", StringComparison.OrdinalIgnoreCase);
        if (invert) hasContent = !hasContent;
        return hasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class CompactNumberConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double num = value switch
        {
            long l => l,
            int i => i,
            double d => d,
            _ => 0
        };
        if (num >= 1_000_000_000) return $"{num / 1_000_000_000:0.##}B";
        if (num >= 1_000_000) return $"{num / 1_000_000:0.##}M";
        if (num >= 1_000) return $"{num / 1_000:0.#}K";
        return num.ToString("N0", culture);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class UtcToLocalShortConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DateTimeOffset dto => dto.ToLocalTime().ToString("MMM dd HH:mm", culture),
            DateTime dt => dt.ToLocalTime().ToString("MMM dd HH:mm", culture),
            _ => "—"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class AuthProviderShortConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is AuthProvider p
            ? (p == AuthProvider.FacebookBusinessGraph ? "FB Business" : "IG Login")
            : "—";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
