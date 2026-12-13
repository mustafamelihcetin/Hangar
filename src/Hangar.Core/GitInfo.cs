using System.Globalization;

namespace Hangar.Core;

/// <summary>What git says about a folder: branch, local changes, sync with the remote, last commit.</summary>
public sealed record GitInfo(
    string Branch,
    int Changed,
    int Ahead,
    int Behind,
    bool HasRemote,
    string? LastMessage,
    DateTimeOffset? LastCommit)
{
    public int Staged { get; init; }
    public int Unstaged { get; init; }
    public int Untracked { get; init; }
    public int Conflicts { get; init; }
    public int Stashes { get; init; }
    /// <summary>The branch tracks a remote branch that no longer exists (deleted after a merge, usually).</summary>
    public bool UpstreamGone { get; init; }
    /// <summary>When the remote was last fetched (FETCH_HEAD); null if never. Ahead/behind are only as fresh as this.</summary>
    public DateTime? LastFetch { get; init; }

    public bool Detached => Branch == "detached";

    /// <summary>Parses `git status --porcelain=v2 --branch --show-stash` plus `git log -1 --format=%ct%x1f%s`.</summary>
    public static GitInfo Parse(string status, string log)
    {
        string branch = "";
        int ahead = 0, behind = 0, changed = 0, staged = 0, unstaged = 0, untracked = 0, conflicts = 0, stashes = 0;
        bool remote = false, ab = false;
        foreach (var raw in status.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line.StartsWith("# branch.head "))
                branch = line["# branch.head ".Length..];
            else if (line.StartsWith("# branch.upstream "))
                remote = true;
            else if (line.StartsWith("# stash "))
                int.TryParse(line["# stash ".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out stashes);
            else if (line.StartsWith("# branch.ab "))
            {
                ab = true;
                foreach (var part in line["# branch.ab ".Length..].Split(' '))
                {
                    if (part.StartsWith('+')) ahead = int.Parse(part[1..], CultureInfo.InvariantCulture);
                    else if (part.StartsWith('-')) behind = int.Parse(part[1..], CultureInfo.InvariantCulture);
                }
            }
            else if (line[0] is '1' or '2')
            {
                changed++;
                if (line.Length > 3)
                {
                    if (line[2] != '.') staged++;
                    if (line[3] != '.') unstaged++;
                }
            }
            else if (line[0] == 'u') { changed++; conflicts++; }
            else if (line[0] == '?') { changed++; untracked++; }
        }
        if (branch == "(detached)") branch = "detached";

        string? message = null;
        DateTimeOffset? when = null;
        var l = log.Trim();
        int sep = l.IndexOf('\x1f');
        if (sep > 0 && long.TryParse(l[..sep], NumberStyles.Integer, CultureInfo.InvariantCulture, out var secs))
        {
            when = DateTimeOffset.FromUnixTimeSeconds(secs);
            message = l[(sep + 1)..];
        }
        return new GitInfo(branch, changed, ahead, behind, remote, message, when)
        {
            Staged = staged,
            Unstaged = unstaged,
            Untracked = untracked,
            Conflicts = conflicts,
            Stashes = stashes,
            // git prints the upstream line but no ahead/behind line when the tracked branch is gone.
            UpstreamGone = remote && !ab,
        };
    }

    /// <summary>A pull can only be done safely, without a merge or touching work in progress, when this holds.</summary>
    public bool CanFastForward => HasRemote && !UpstreamGone && !Detached && Behind > 0 && Ahead == 0 && Changed == 0;
}
