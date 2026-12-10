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
    /// <summary>Parses `git status --porcelain=v2 --branch` plus `git log -1 --format=%ct%x1f%s`.</summary>
    public static GitInfo Parse(string status, string log)
    {
        string branch = "";
        int ahead = 0, behind = 0, changed = 0;
        bool remote = false;
        foreach (var raw in status.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line.StartsWith("# branch.head "))
                branch = line["# branch.head ".Length..];
            else if (line.StartsWith("# branch.upstream "))
                remote = true;
            else if (line.StartsWith("# branch.ab "))
            {
                foreach (var part in line["# branch.ab ".Length..].Split(' '))
                {
                    if (part.StartsWith('+')) ahead = int.Parse(part[1..], CultureInfo.InvariantCulture);
                    else if (part.StartsWith('-')) behind = int.Parse(part[1..], CultureInfo.InvariantCulture);
                }
            }
            else if (line[0] is '1' or '2' or 'u' or '?')
                changed++;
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
        return new GitInfo(branch, changed, ahead, behind, remote, message, when);
    }
}
