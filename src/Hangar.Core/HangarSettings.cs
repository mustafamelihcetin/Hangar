using System.Text.Json;

namespace Hangar.Core;

/// <summary>Where to look for projects, which to hide, which to pin. Lives in %AppData%\Hangar.</summary>
public sealed class HangarSettings
{
    public List<string> Roots { get; set; } = [];
    public List<string> Hidden { get; set; } = [];
    public List<string> Pinned { get; set; } = [];
    /// <summary>Optional backup log; a project's last backup time is read from it by folder name.</summary>
    public string? BackupLog { get; set; }
    /// <summary>Folder → tags; filter with "#tag" in the search box.</summary>
    public Dictionary<string, List<string>> Tags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Fetch every repo in the background this often so ahead/behind stay true. 0 turns it off.</summary>
    public int FetchMinutes { get; set; } = 15;
    /// <summary>A backup older than this many days is flagged.</summary>
    public int BackupStaleDays { get; set; } = 3;

    public List<string> TagsOf(string dir) => Tags.TryGetValue(dir, out var t) ? t : [];

    public void SetTags(string dir, List<string> tags)
    {
        if (tags.Count == 0) Tags.Remove(dir);
        else Tags[dir] = tags;
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hangar", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static HangarSettings Load(string path, Func<HangarSettings> defaults)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<HangarSettings>(File.ReadAllText(path)) is { } s)
            {
                // JSON gives a case-sensitive dictionary; folder paths are not.
                s.Tags = new(s.Tags ?? [], StringComparer.OrdinalIgnoreCase);
                return s;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        var d = defaults();
        d.Save(path);
        return d;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }

    public bool IsPinned(string dir) => Pinned.Contains(dir, StringComparer.OrdinalIgnoreCase);

    public void TogglePin(string dir)
    {
        if (IsPinned(dir)) Pinned.RemoveAll(p => string.Equals(p, dir, StringComparison.OrdinalIgnoreCase));
        else Pinned.Add(dir);
    }
}
