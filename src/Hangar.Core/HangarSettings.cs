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

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hangar", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static HangarSettings Load(string path, Func<HangarSettings> defaults)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<HangarSettings>(File.ReadAllText(path)) is { } s)
                return s;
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
