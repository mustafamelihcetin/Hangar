using System.Globalization;
using System.Text.RegularExpressions;

namespace Hangar.Core;

/// <summary>Reads the last successful backup time per project from a backup log with lines like
/// "2026-12-11 01:23:50  web-app: robocopy kodu 0 (tamam)".</summary>
public static partial class BackupLog
{
    public static Dictionary<string, DateTime> Parse(IEnumerable<string> lines)
    {
        var last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var m = LineRegex().Match(line);
            if (!m.Success) continue;
            if (!DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                continue;
            last[m.Groups[2].Value] = t;
        }
        return last;
    }

    public static Dictionary<string, DateTime> Read(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadLines(path)) : []; }
        catch (IOException) { return []; }
    }

    [GeneratedRegex(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\s+(.+?): robocopy kodu \d+ \(tamam\)")]
    private static partial Regex LineRegex();
}
