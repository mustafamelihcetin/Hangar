using System.Diagnostics;

namespace Hangar.Core;

/// <summary>Runs git quietly: never prompts for credentials, never takes the index lock just to read.</summary>
public static class Git
{
    public sealed record Result(int ExitCode, string Output, string Error)
    {
        public bool Ok => ExitCode == 0;
    }

    public static Result? Run(string dir, string args, int timeoutMs = 8000)
    {
        try
        {
            var psi = new ProcessStartInfo("git", $"-C \"{dir}\" --no-optional-locks -c core.quotepath=off {args}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            // A background fetch must fail rather than pop a login window or hang on a prompt.
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.Environment["GCM_INTERACTIVE"] = "never";
            psi.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch (InvalidOperationException) { } return null; }
            return new Result(p.ExitCode, output.Result, error.Result);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }

    public static bool IsRepo(string dir) => Directory.Exists(Path.Combine(dir, ".git"));

    public static GitInfo? Read(string dir)
    {
        if (!IsRepo(dir)) return null;
        var status = Run(dir, "status --porcelain=v2 --branch --show-stash");
        if (status is not { Ok: true }) return null;
        var log = Run(dir, "log -1 --format=%ct%x1f%s");
        var head = Path.Combine(dir, ".git", "FETCH_HEAD");
        return GitInfo.Parse(status.Output, log is { Ok: true } ? log.Output : "") with
        {
            LastFetch = File.Exists(head) ? File.GetLastWriteTime(head) : null,
        };
    }

    public static Result? Fetch(string dir) => Run(dir, "fetch --quiet --prune", 60_000);

    /// <summary>Pulls only when nothing can go wrong: clean tree, nothing unpushed, fast-forward only.</summary>
    public static Result? PullIfSafe(string dir, GitInfo info) =>
        info.CanFastForward ? Run(dir, "merge --ff-only --quiet @{u}", 60_000) : null;
}
