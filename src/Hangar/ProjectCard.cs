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
    public List<string> Tags { get; init; } = [];
    public List<Issue> Issues { get; init; } = [];
    public int Attention => Health.Score(Issues.Where(i => i != Issue.FetchStale));

    private static string T(string en, string tr) => Ago.Turkish ? tr : en;
    private static string AgoText(DateTime t) => Ago.Format(new DateTimeOffset(t), DateTimeOffset.Now);

    public string Branch => Git?.Branch is { Length: > 0 } b ? b : "";
    public Visibility BranchVisible => Branch.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string State => Git switch
    {
        null => T("no git", "git yok"),
        { Conflicts: > 0 } g => T($"{g.Conflicts} conflict", $"{g.Conflicts} çakışma"),
        { Changed: > 0 } g => T($"{g.Changed} changed", $"{g.Changed} değişiklik"),
        _ => T("clean", "temiz"),
    };

    public Brush StateDot => Git switch
    {
        null => Gray,
        { Conflicts: > 0 } => Red,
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
    public string StateDetail => Git is { Changed: > 0 } g
        ? T($"{g.Staged} staged · {g.Unstaged} modified · {g.Untracked} new" + (g.Conflicts > 0 ? $" · {g.Conflicts} conflicts" : ""),
            $"{g.Staged} hazır · {g.Unstaged} düzenlenmiş · {g.Untracked} yeni" + (g.Conflicts > 0 ? $" · {g.Conflicts} çakışma" : ""))
        : State;

    public string SyncDetail => Git switch
    {
        null or { HasRemote: false } => "",
        { LastFetch: { } f } => T($"Checked with remote {AgoText(f)}", $"Uzakla karşılaştırma: {AgoText(f)}"),
        _ => T("Never fetched: these numbers may be out of date", "Hiç fetch edilmedi: sayılar eski olabilir"),
    };
    public double SyncOpacity => Issues.Contains(Issue.FetchStale) ? 0.55 : 1;

    public string Stash => Git is { Stashes: > 0 } g ? $"stash {g.Stashes}" : "";
    public Visibility StashVisible => Stash.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GoneVisible => Git is { UpstreamGone: true } ? Visibility.Visible : Visibility.Collapsed;
    public string GoneText => T("remote branch deleted", "uzak dal silinmiş");

    public string TagLine => string.Join("  ", Tags.Select(t => "#" + t));
    public Visibility TagsVisible => Tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Brush BackupBrush => Issues.Contains(Issue.BackupStale) ? Amber : Neutral;

    public Visibility SyncVisible => Sync.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string LastLine => Git?.LastMessage is { } m && Git.LastCommit is { } c
        ? $"{m}  ·  {Ago.Format(c, DateTimeOffset.Now)}"
        : T($"Edited {AgoText(LastTouched)}", $"Düzenlendi: {AgoText(LastTouched)}");

    public string BackupLine => LastBackup is { } b
        ? (Issues.Contains(Issue.BackupStale) ? "⚠ " : "") + T($"Backup {AgoText(b)}", $"Yedek: {AgoText(b)}")
        : "";
    public Visibility BackupVisible => BackupLine.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The newest moment anything happened here — for sorting.</summary>
    public DateTime Activity => Git?.LastCommit?.LocalDateTime is { } c && c > LastTouched ? c : LastTouched;

    private static readonly Brush Green = Frozen(0x3F, 0xB9, 0x50);
    private static readonly Brush Amber = Frozen(0xE0, 0x9B, 0x2D);
    private static readonly Brush Gray = Frozen(0x8A, 0x8A, 0x8A);
    private static readonly Brush Red = Frozen(0xE0, 0x4F, 0x4F);
    private static Brush Neutral => (Brush)Application.Current.FindResource("TextFillColorSecondaryBrush");
    private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    public static ProjectCard Load(string dir, HangarSettings s, IReadOnlyDictionary<string, DateTime> backups)
    {
        DateTime? backup = backups.TryGetValue(Path.GetFileName(dir), out var b) ? b : null;
        var git = Hangar.Core.Git.Read(dir);
        return new ProjectCard
        {
            Dir = dir,
            Pinned = s.IsPinned(dir),
            Git = git,
            Tags = s.TagsOf(dir),
            LastTouched = Directory.GetLastWriteTime(dir),
            LastBackup = backup,
            Issues = Health.Assess(git, backup, s.BackupLog is not null, DateTime.Now, s.BackupStaleDays),
        };
    }
}
