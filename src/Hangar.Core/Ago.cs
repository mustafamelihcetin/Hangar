namespace Hangar.Core;

/// <summary>"3 min ago" / "3 dk önce" — short relative times for cards.</summary>
public static class Ago
{
    public static bool Turkish { get; set; } =
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

    public static string Format(DateTimeOffset then, DateTimeOffset now)
    {
        var d = now - then;
        if (d < TimeSpan.Zero) d = TimeSpan.Zero;
        (double n, string en, string tr) = d.TotalMinutes < 1 ? (0, "just now", "az önce")
            : d.TotalHours < 1 ? (Math.Floor(d.TotalMinutes), "min", "dk")
            : d.TotalDays < 1 ? (Math.Floor(d.TotalHours), "h", "sa")
            : d.TotalDays < 30 ? (Math.Floor(d.TotalDays), "d", "gün")
            : d.TotalDays < 365 ? (Math.Floor(d.TotalDays / 30), "mo", "ay")
            : (Math.Floor(d.TotalDays / 365), "y", "yıl");
        if (n == 0) return Turkish ? tr : en;
        return Turkish ? $"{n} {tr} önce" : $"{n} {en} ago";
    }
}
