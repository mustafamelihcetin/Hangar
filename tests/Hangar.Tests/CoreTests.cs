using Hangar.Core;

namespace Hangar.Tests;

public class CoreTests
{
    [Fact]
    public void Parses_branch_changes_and_sync()
    {
        var status = "# branch.oid abc\n# branch.head main\n# branch.upstream origin/main\n# branch.ab +2 -1\n" +
                     "1 .M N... 100644 100644 100644 a b src/x.cs\n? notes.txt\n";
        var g = GitInfo.Parse(status, "1765400000\u001fFix the thing\n");

        Assert.Equal("main", g.Branch);
        Assert.Equal(2, g.Changed);
        Assert.Equal(2, g.Ahead);
        Assert.Equal(1, g.Behind);
        Assert.True(g.HasRemote);
        Assert.Equal("Fix the thing", g.LastMessage);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765400000), g.LastCommit);
    }

    [Fact]
    public void Empty_repo_has_no_commit_and_no_remote()
    {
        var g = GitInfo.Parse("# branch.oid (initial)\n# branch.head main\n", "");
        Assert.False(g.HasRemote);
        Assert.Null(g.LastCommit);
        Assert.Equal(0, g.Changed);
    }

    [Theory]
    [InlineData(0.2, "just now")]
    [InlineData(5, "5 min ago")]
    [InlineData(150, "2 h ago")]
    [InlineData(60 * 24 * 3, "3 d ago")]
    [InlineData(60 * 24 * 70, "2 mo ago")]
    public void Relative_times_read_naturally(double minutes, string expected)
    {
        Ago.Turkish = false;
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(expected, Ago.Format(now.AddMinutes(-minutes), now));
    }

    [Fact]
    public void Scanner_finds_marked_folders_and_skips_hidden_ones()
    {
        var root = Directory.CreateTempSubdirectory("hangar").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "app", ".git"));
            Directory.CreateDirectory(Path.Combine(root, "web"));
            File.WriteAllText(Path.Combine(root, "web", "package.json"), "{}");
            Directory.CreateDirectory(Path.Combine(root, "photos"));
            Directory.CreateDirectory(Path.Combine(root, "old", ".git"));

            var found = ProjectScanner.Scan([root], [Path.Combine(root, "old")]).Select(Path.GetFileName);
            Assert.Equal(["app", "web"], found);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Backup_log_keeps_the_last_successful_run_per_project()
    {
        var map = BackupLog.Parse(
        [
            "2026-12-10 03:00:05  web-app: robocopy kodu 1 (tamam)",
            "2026-12-11 03:00:04  api-server: robocopy kodu 9 (HATA)",
            "2026-12-11 03:00:09  web-app: robocopy kodu 0 (tamam)",
            "2026-12-11 03:00:09  --- bitti",
        ]);
        Assert.Equal(new DateTime(2026, 12, 11, 3, 0, 9), map["web-app"]);
        Assert.False(map.ContainsKey("api-server"));
    }

    [Fact]
    public void Pins_toggle_ignoring_case()
    {
        var s = new HangarSettings();
        s.TogglePin(@"D:\web-app");
        Assert.True(s.IsPinned(@"d:\web-app"));
        s.TogglePin(@"D:\WEB-APP");
        Assert.Empty(s.Pinned);
    }
}
