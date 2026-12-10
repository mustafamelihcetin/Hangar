namespace Hangar.Core;

/// <summary>Finds project folders one level under each root (a folder with a repo, solution or manifest).</summary>
public static class ProjectScanner
{
    private static readonly string[] Markers =
        [".git", "package.json", "pyproject.toml", "Cargo.toml", "go.mod", "pubspec.yaml", "requirements.txt", "CLAUDE.md"];
    private static readonly string[] MarkerPatterns = ["*.sln", "*.slnx", "*.csproj"];

    public static bool IsProject(string dir)
    {
        try
        {
            foreach (var m in Markers)
                if (File.Exists(Path.Combine(dir, m)) || Directory.Exists(Path.Combine(dir, m))) return true;
            foreach (var p in MarkerPatterns)
                if (Directory.EnumerateFiles(dir, p).Any()) return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        return false;
    }

    public static List<string> Scan(IEnumerable<string> roots, IEnumerable<string> hidden)
    {
        var skip = new HashSet<string>(hidden.Select(Norm), StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<DirectoryInfo> dirs;
            try { dirs = new DirectoryInfo(root).EnumerateDirectories().ToList(); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { continue; }

            foreach (var d in dirs)
            {
                if (d.Name.StartsWith('.') || d.Name.StartsWith('$')) continue;
                if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                if (skip.Contains(Norm(d.FullName))) continue;
                if (IsProject(d.FullName)) found.Add(d.FullName);
            }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string Norm(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
}
