using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Diffview.Tests.Git;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/orchestrator-state with node on a temporary main clone and its worktrees.
// GitHub and herdr-core are fake `gh` and `hc` commands placed first on the PATH: they answer the
// calls of the script with fixed data, already filtered by `--jq` as the real `gh` would.
public sealed class OrchestratorStateScriptTests : IDisposable
{
    // bash: the echo of dash would turn the `\n` of the JSON strings into line breaks.
    private const string FakeGh = """
        #!/usr/bin/env bash
        case "$*" in
          "api user "*) echo me ;;
          "pr list --state open "*) echo '[{"url":"u20","headRefName":"fix/8-other","isCrossRepository":false},
            {"url":"u22","headRefName":"feat/7-thing"}, {"url":"u21","headRefName":"feat/9-fork","isCrossRepository":true}]' ;;
          "pr list --head feat/7-thing "*) echo '[{"url":"u22","state":"OPEN","createdAt":"2026-02"},
            {"url":"u19","state":"CLOSED","createdAt":"2026-01"}]' ;;
          "issue view 7 "*) echo '["Orchestrateur : tâche bloquée (x).", "Orchestrateur : tâche démarrée (b).",
            "Orchestrateur : relance de la session de tâche (checks en échec).", "Orchestrateur : tâche bloquée (démarrage impossible)."]' ;;
          *) echo "unexpected: gh $*" >&2; exit 1 ;;
        esac
        """;

    private const string FakeHc = """
        #!/bin/sh
        case "$*" in
          "server status") echo '{}' ;;
          "get "*-task-7) echo '{"state":"live","status":{"state":"idle"}}' ;;
          "get "*-task-8) echo '{"error":{"kind":"blocked"}}' >&2; exit 3 ;;
          "get "*) echo '{"error":{"kind":"not_found"}}' >&2; exit 3 ;;
          *) echo "unexpected: hc $*" >&2; exit 1 ;;
        esac
        """;

    private readonly TestRepo _repo = new();
    private readonly string _fakeBin;

    public OrchestratorStateScriptTests()
    {
        // Next to the repository, in the folder that TestRepo deletes.
        _fakeBin = Path.Combine(Path.GetDirectoryName(_repo.RepositoryPath)!, "bin");
        // The orchestrator runs where herdr-core runs, not on Windows; each test skips itself first.
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        _repo.WriteFile(".opencode/commands/orchestrate.md", "rules\n");
        _repo.Commit("chore: initial commit", "The rules read from origin/main.");
        // The clone is its own origin: `origin/main` exists without a network.
        _repo.Git.Run("remote", "add", "origin", _repo.RepositoryPath);
        _repo.Git.Run("fetch", "origin");
        Directory.CreateDirectory(_fakeBin);
        File.WriteAllText(Path.Combine(_fakeBin, "gh"), FakeGh + "\n");
        File.WriteAllText(Path.Combine(_fakeBin, "hc"), FakeHc + "\n");
        File.SetUnixFileMode(Path.Combine(_fakeBin, "gh"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        File.SetUnixFileMode(Path.Combine(_fakeBin, "hc"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void PrintsTheIssuesInProgressAndTheOwnTasks()
    {
        SkipOnWindows();
        var root = _repo.Git.Run("rev-parse", "--show-toplevel").Trim();
        // An own task (worktree in <root>/../repo.worktrees) and an issue in progress in another checkout.
        var ownDir = Path.Combine(Path.GetDirectoryName(root)!, "repo.worktrees", "7-thing");
        _repo.Git.Run("worktree", "add", "-b", "feat/7-thing", ownDir);
        _repo.Git.Run("branch", "fix/8-other");
        // SHA-1 only names the terminal of a clone (the rule of the script), it protects nothing.
#pragma warning disable CA5350
        var hash = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(root)))[..6];
#pragma warning restore CA5350
        // Watches of issue 7 by this clone and by another clone of the same folder name (another
        // hash): each clone only counts its own, which `watch-pr-<n>` could not tell apart.
        using var watch = StartNamedProcess($"watch-pr-repo-{hash}-task-7");
        using var otherWatch = StartNamedProcess("watch-pr-repo-000000-task-7");

        var (exitCode, output) = RunState(root);
        watch.Kill(entireProcessTree: true);
        otherWatch.Kill(entireProcessTree: true);

        Assert.True(exitCode == 0, output);
        Assert.Equal(
            $"""
            compact: no
            rules: read them again from main
            start-blocked: yes
            slots: 2 of 3
            issue #7 own branch=feat/7-thing dir={ownDir}
              task=repo-{hash}-task-7 session=live/idle running=no listened=no
              pr=OPEN u22 watched=yes
              blocked=yes relaunches=checks en échec
              last-comment=Orchestrateur : tâche bloquée (démarrage impossible).
            issue #8 not-own branch=fix/8-other dir=-
              task=repo-{hash}-task-8 session=live/blocked running=yes listened=no

            """.ReplaceLineEndings("\n"),
            output);
    }

    [Fact]
    public void AsksForACompactionEveryTenCallsThenToReadTheRulesAgain()
    {
        SkipOnWindows();
        var root = _repo.Git.Run("rev-parse", "--show-toplevel").Trim();

        var heads = Enumerable.Range(0, 11)
            .Select(_ => string.Join(" | ", RunState(root).Output.Split('\n').Take(2)))
            .ToList();

        Assert.Equal("compact: no | rules: read them again from main", heads[0]);
        Assert.All(heads[1..9], head => Assert.Equal("compact: no | rules: unchanged", head));
        Assert.Equal("compact: yes | rules: unchanged", heads[9]);
        Assert.Equal("compact: no | rules: read them again from main", heads[10]);
    }

    [Fact]
    public void FailsOutsideTheMainClone()
    {
        SkipOnWindows();
        var worktree = _repo.AddWorktree("feat/7-thing");

        var (exitCode, output) = RunState(worktree);

        Assert.Equal(1, exitCode);
        Assert.Equal("error: not the main clone: run the orchestrator from the main clone\n", output);
    }

    // The test project copies scripts/orchestrator-state next to its binaries (Diffview.Tests.csproj).
    private static void SkipOnWindows() =>
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The orchestrator does not run on Windows (herdr-core).");

    // A background command named as the orchestrator names it: the last word of its command line.
    private static Process StartNamedProcess(string name)
    {
        var startInfo = new ProcessStartInfo("bash") { UseShellExecute = false };
        // `; true`: a lone command would replace bash (exec), and its command line with it.
        foreach (var argument in new[] { "-c", "sleep 60; true", name })
        {
            startInfo.ArgumentList.Add(argument);
        }
        return Process.Start(startInfo)!;
    }

    private (int ExitCode, string Output) RunState(string directory)
    {
        var startInfo = new ProcessStartInfo("node")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "scripts", "orchestrator-state"));
        foreach (var (name, value) in _repo.IsolatedEnvironment)
        {
            startInfo.Environment[name] = value;
        }
        startInfo.Environment.Remove("GIT_DIR");
        startInfo.Environment.Remove("GIT_WORK_TREE");
        startInfo.Environment.Remove("GIT_INDEX_FILE");
        startInfo.Environment["PATH"] = _fakeBin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("scripts/orchestrator-state did not exit within one minute.");
        }
        return (process.ExitCode, output + error.Result);
    }
}
