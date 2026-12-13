namespace Hangar.Core;

public enum Issue
{
    Conflicts,
    UpstreamGone,
    Behind,
    Unpushed,
    Uncommitted,
    BackupStale,
    FetchStale,
}

/// <summary>What on a project needs a look, most urgent first. One rule set for the card, the sort and the summary.</summary>
public static class Health
{
    /// <summary>Weights for sorting: a conflict outranks everything, an old fetch is only a hint.</summary>
    private static int Weight(Issue i) => i switch
    {
        Issue.Conflicts => 100,
        Issue.UpstreamGone => 40,
        Issue.Behind => 30,
        Issue.Unpushed => 25,
        Issue.Uncommitted => 20,
        Issue.BackupStale => 15,
        _ => 5,
    };

    public static List<Issue> Assess(GitInfo? git, DateTime? lastBackup, bool backupsTracked, DateTime now,
        int backupStaleDays = 3, int fetchStaleHours = 24)
    {
        var list = new List<Issue>();
        if (git is not null)
        {
            if (git.Conflicts > 0) list.Add(Issue.Conflicts);
            if (git.UpstreamGone) list.Add(Issue.UpstreamGone);
            if (git.Behind > 0) list.Add(Issue.Behind);
            if (git.Ahead > 0) list.Add(Issue.Unpushed);
            if (git.Changed > 0) list.Add(Issue.Uncommitted);
            if (git.HasRemote && !git.UpstreamGone &&
                (git.LastFetch is not { } f || now - f > TimeSpan.FromHours(fetchStaleHours)))
                list.Add(Issue.FetchStale);
        }
        // Only projects the backup job knows about: flagging every folder outside its scope would be noise.
        if (backupsTracked && lastBackup is { } b && now - b > TimeSpan.FromDays(backupStaleDays))
            list.Add(Issue.BackupStale);
        return [.. list.OrderByDescending(Weight)];
    }

    public static int Score(IEnumerable<Issue> issues) => issues.Sum(Weight);
}
