using Hangar.Core;

namespace Hangar.Tests;

/// <summary>The gaps found against RepoZ, GitKraken, gitpane and Project Manager, as checks.</summary>
public class CompetitiveTests
{
    [Fact]
    public void Status_splits_staged_unstaged_untracked_conflicts_and_stashes()
    {
        var status = "# branch.head main\n# branch.upstream origin/main\n# branch.ab +0 -0\n# stash 3\n" +
                     "1 M. N... 100644 100644 100644 a b staged.cs\n" +
                     "1 .M N... 100644 100644 100644 a b edited.cs\n" +
                     "1 MM N... 100644 100644 100644 a b both.cs\n" +
                     "u UU N... 100644 100644 100644 100644 a b c clash.cs\n" +
                     "? new.txt\n";
        var g = GitInfo.Parse(status, "");
        Assert.Equal(5, g.Changed);
        Assert.Equal(2, g.Staged);
        Assert.Equal(2, g.Unstaged);
        Assert.Equal(1, g.Untracked);
        Assert.Equal(1, g.Conflicts);
        Assert.Equal(3, g.Stashes);
        Assert.False(g.UpstreamGone);
    }

    [Fact]
    public void Upstream_without_ab_line_means_it_was_deleted()
    {
        var g = GitInfo.Parse("# branch.head feature\n# branch.upstream origin/feature\n", "");
        Assert.True(g.UpstreamGone);
        Assert.False(g.CanFastForward);
    }

    [Theory]
    [InlineData("+0 -2", "", true)]
    [InlineData("+1 -2", "", false)]          // diverged: would need a merge
    [InlineData("+0 -2", "? x.txt\n", false)] // work in progress is never touched
    [InlineData("+0 -0", "", false)]          // nothing to pull
    public void Fast_forward_only_when_safe(string ab, string extra, bool expected)
    {
        var g = GitInfo.Parse($"# branch.head main\n# branch.upstream origin/main\n# branch.ab {ab}\n{extra}", "");
        Assert.Equal(expected, g.CanFastForward);
    }

    [Fact]
    public void Health_ranks_conflicts_first_and_flags_old_backups_and_fetches()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0);
        var g = GitInfo.Parse("# branch.head main\n# branch.upstream origin/main\n# branch.ab +1 -0\nu UU N... 1 1 1 1 a b c f\n", "")
            with { LastFetch = now.AddDays(-2) };
        var issues = Health.Assess(g, now.AddDays(-5), backupsTracked: true, now);
        Assert.Equal(Issue.Conflicts, issues[0]);
        Assert.Contains(Issue.Unpushed, issues);
        Assert.Contains(Issue.BackupStale, issues);
        Assert.Contains(Issue.FetchStale, issues);

        var fine = GitInfo.Parse("# branch.head main\n# branch.upstream origin/main\n# branch.ab +0 -0\n", "")
            with { LastFetch = now.AddMinutes(-5) };
        Assert.Empty(Health.Assess(fine, now.AddHours(-3), backupsTracked: true, now));
        Assert.Empty(Health.Assess(null, null, backupsTracked: false, now));
        Assert.Empty(Health.Assess(null, null, backupsTracked: true, now)); // outside the backup job: no alarm
    }

    [Theory]
    [InlineData("hang", true)]
    [InlineData("#wo", true)]
    [InlineData("hang #work", true)]
    [InlineData("#home", false)]
    [InlineData("dusk", false)]
    public void Search_matches_names_and_tags(string q, bool expected) =>
        Assert.Equal(expected, ProjectQuery.Matches("Hangar", ["work", "wpf"], q));

    [Fact]
    public void Tags_are_trimmed_and_unique() =>
        Assert.Equal(["web", "Work"], ProjectQuery.ParseTags(" #web, Work ,web "));

    [Fact]
    public void Tags_survive_a_save_and_ignore_path_case()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("hangar").FullName, "s.json");
        try
        {
            var s = new HangarSettings();
            s.SetTags(@"D:\Web", ["work"]);
            s.Save(path);
            var back = HangarSettings.Load(path, () => new HangarSettings());
            Assert.Equal(["work"], back.TagsOf(@"d:\web"));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    // Real git, real repos: a remote, a clone, a commit pushed from elsewhere.
    private static void G(string dir, string args) => Assert.True(Git.Run(dir, args)!.Ok, args);

    private static (string root, string clone, string other) Remote()
    {
        var root = Directory.CreateTempSubdirectory("hangar-git").FullName;
        var origin = Path.Combine(root, "origin.git");
        G(root, $"init --bare -b main \"{origin}\"");
        G(root, $"clone -q \"{origin}\" clone");
        G(root, $"clone -q \"{origin}\" other");
        var clone = Path.Combine(root, "clone");
        var other = Path.Combine(root, "other");
        foreach (var d in new[] { clone, other }) { G(d, "config user.email t@t"); G(d, "config user.name t"); }
        File.WriteAllText(Path.Combine(other, "a.txt"), "1");
        G(other, "add ."); G(other, "commit -qm one"); G(other, "push -q origin HEAD:main");
        G(clone, "pull -q origin main"); G(clone, "branch -u origin/main");
        return (root, clone, other);
    }

    private static void Clean(string root)
    {
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(root, true);
    }

    [Fact]
    public void Fetch_reveals_behind_and_safe_pull_catches_up()
    {
        var (root, clone, other) = Remote();
        try
        {
            File.WriteAllText(Path.Combine(other, "b.txt"), "2");
            G(other, "add ."); G(other, "commit -qm two"); G(other, "push -q origin HEAD:main");

            Assert.Equal(0, Git.Read(clone)!.Behind);   // the card would lie without a fetch
            Assert.True(Git.Fetch(clone)!.Ok);
            var info = Git.Read(clone)!;
            Assert.Equal(1, info.Behind);
            Assert.NotNull(info.LastFetch);

            Assert.True(Git.PullIfSafe(clone, info)!.Ok);
            Assert.Equal(0, Git.Read(clone)!.Behind);
            Assert.True(File.Exists(Path.Combine(clone, "b.txt")));
        }
        finally { Clean(root); }
    }

    [Fact]
    public void Safe_pull_leaves_dirty_repos_alone()
    {
        var (root, clone, other) = Remote();
        try
        {
            File.WriteAllText(Path.Combine(other, "b.txt"), "2");
            G(other, "add ."); G(other, "commit -qm two"); G(other, "push -q origin HEAD:main");
            File.WriteAllText(Path.Combine(clone, "wip.txt"), "mine");
            Git.Fetch(clone);
            var info = Git.Read(clone)!;
            Assert.Null(Git.PullIfSafe(clone, info));
            Assert.Equal(1, Git.Read(clone)!.Behind);
        }
        finally { Clean(root); }
    }

    [Fact]
    public void Deleted_remote_branch_shows_as_gone()
    {
        var (root, clone, _) = Remote();
        try
        {
            G(clone, "checkout -qb feature"); G(clone, "push -qu origin feature");
            G(clone, "push -q origin --delete feature");
            Git.Fetch(clone);
            Assert.True(Git.Read(clone)!.UpstreamGone);
        }
        finally { Clean(root); }
    }
}
