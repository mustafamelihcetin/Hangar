using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Hangar.Core;

namespace Hangar;

/// <summary>Everything one card shows. Built off the UI thread, then bound.</summary>
public sealed class ProjectCard
{
    public required string Dir { get; init; }
    public string Name => Path.GetFileName(Dir);
    public string Location => Path.GetDirectoryName(Dir) ?? "";
    public bool Pinned { get; set; }
    public GitInfo? Git { get; init; }
    public DateTime LastTouched { get; init; }
    public DateTime? LastBackup { get; init; }

    private static string T(string en, string tr) => Ago.Turkish ? tr : en;
    private static string AgoText(DateTime t) => Ago.Format(new DateTimeOffset(t), DateTimeOffset.Now);

    public string Branch => Git?.Branch is { Length: > 0 } b ? b : "";
    public Visibility BranchVisible => Branch.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string State => Git switch
    {
        null => T("no git", "git yok"),
        { Changed: > 0 } g => T($"{g.Changed} changed", $"{g.Changed} değişiklik"),
        _ => T("clean", "temiz"),
    };

    public Brush StateDot => Git switch
    {
        null => Gray,
        { Changed: > 0 } => Amber,
        _ => Green,
    };

    public string Sync => Git switch
    {
        null => "",
        { HasRemote: false } => T("local only", "yalnız yerel"),
        { Ahead: 0, Behind: 0 } => T("in sync", "eşit"),
        var g => $"{(g.Ahead > 0 ? $"↑{g.Ahead} " : "")}{(g.Behind > 0 ? $"↓{g.Behind}" : "")}".Trim(),
    };
    public Visibility SyncVisible => Sync.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string LastLine => Git?.LastMessage is { } m && Git.LastCommit is { } c
        ? $"{m}  ·  {Ago.Format(c, DateTimeOffset.Now)}"
        : T($"Edited {AgoText(LastTouched)}", $"Düzenlendi: {AgoText(LastTouched)}");

    public string BackupLine => LastBackup is { } b ? T($"Backup {AgoText(b)}", $"Yedek: {AgoText(b)}") : "";
    public Visibility BackupVisible => LastBackup is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The newest moment anything happened here — for sorting.</summary>
    public DateTime Activity => Git?.LastCommit?.LocalDateTime is { } c && c > LastTouched ? c : LastTouched;

    private static readonly Brush Green = Frozen(0x3F, 0xB9, 0x50);
    private static readonly Brush Amber = Frozen(0xE0, 0x9B, 0x2D);
    private static readonly Brush Gray = Frozen(0x8A, 0x8A, 0x8A);
    private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    public static ProjectCard Load(string dir, HangarSettings s, IReadOnlyDictionary<string, DateTime> backups)
    {
        GitInfo? git = null;
        if (Directory.Exists(Path.Combine(dir, ".git")))
        {
            var status = RunGit(dir, "status --porcelain=v2 --branch");
            var log = RunGit(dir, "log -1 --format=%ct%x1f%s");
            if (status is not null) git = GitInfo.Parse(status, log ?? "");
        }

        DateTime? backup = backups.TryGetValue(Path.GetFileName(dir), out var b) ? b : null;

        return new ProjectCard
        {
            Dir = dir,
            Pinned = s.IsPinned(dir),
            Git = git,
            LastTouched = Directory.GetLastWriteTime(dir),
            LastBackup = backup,
        };
    }

    private static string? RunGit(string dir, string args)
    {
        try
        {
            var psi = new ProcessStartInfo("git", $"-C \"{dir}\" -c core.quotepath=off {args}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(8000)) { p.Kill(); return null; }
            return p.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }
}
