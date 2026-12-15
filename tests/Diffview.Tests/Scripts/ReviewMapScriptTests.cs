using System.Diagnostics;
using Diffview.Git;
using Diffview.Tests.Git;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/review-map with bash on a temporary repository.
public sealed class ReviewMapScriptTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void GroupsTheChangesSinceTheMergeBaseByCategory()
    {
        _repo.WriteFile("README.md", "# Title\n");
        _repo.WriteFile("src/Diffview/Output/Old.cs", "one\ntwo\nthree\nfour\nfive\n");
        _repo.Commit("chore: initial commit", "Base of the branch.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("src/Diffview/Git/Reader.cs", "a\nb\nc\n");
        // A rename is classified by its new path, with the lines changed along with it.
        _repo.Git.Run("mv", "src/Diffview/Output/Old.cs", "src/Diffview/Git/Renamed.cs");
        _repo.WriteFile("src/Diffview/Git/Renamed.cs", "one\ntwo\nTHREE\nfour\nfive\n");
        _repo.WriteFile("src/Diffview/Output/Text.cs", "a\nb\n");
        _repo.WriteFile("tests/Diffview.Tests/FooTests.cs", "a\nb\nc\nd\n");
        _repo.WriteFile("tests/Diffview.Tests/Fixtures/Helper.cs", "a\n");
        _repo.WriteFile("README.md", "# Title\nMore.\n");
        _repo.WriteFile("web/src/views/App.test.tsx", "a\n");
        _repo.WriteFile("tools/thing.txt", "a\nb\n");
        // A folder pattern of the map (`scripts/`) only matches at the root.
        _repo.WriteFile("docs/scripts/note.txt", "a\n");
        // Binary files count as 0 lines.
        File.WriteAllBytes(Path.Combine(_repo.RepositoryPath, "logo.png"), [0, 1, 2]);
        _repo.WriteFile("web/package-lock.json", string.Concat(Enumerable.Repeat("{}\n", 10)));
        _repo.Commit("feat: change one file per category", "Input of the review map.");
        // A commit of the base made after the branch started is not part of the branch.
        _repo.Git.Run("switch", "main");
        _repo.WriteFile("docs/later.md", "later\n");
        _repo.Commit("docs: add a later page", "Not on the branch.");
        _repo.Git.Run("switch", "feature");

        var (exitCode, output, error) = RunReviewMap("main");

        Assert.True(exitCode == 0, error);
        Assert.Equal(
            """
            | Category | Files | Added | Deleted |
            | --- | ---: | ---: | ---: |
            | critical | 2 | 4 | 1 |
            | production | 1 | 2 | 0 |
            | test | 2 | 5 | 0 |
            | fixture | 1 | 1 | 0 |
            | docs-config | 1 | 1 | 0 |
            | unclassified | 3 | 3 | 0 |
            | lockfiles (not in the volume) | 1 | 10 | 0 |

            Volume (lockfiles excluded): 17 changed lines.

            Unclassified files, to review as critical and to add to the map in scripts/review-map:

            - `docs/scripts/note.txt`
            - `logo.png`
            - `tools/thing.txt`

            """.ReplaceLineEndings("\n"),
            output);
    }

    [Fact]
    public void ListsEveryFileInReviewOrderWithFiles()
    {
        _repo.WriteFile("README.md", "# Title\n");
        _repo.WriteFile("src/Diffview/Output/Old.cs", "one\ntwo\nthree\nfour\nfive\n");
        _repo.Commit("chore: initial commit", "Base of the branch.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("web/package-lock.json", "{}\n{}\n");
        _repo.WriteFile("README.md", "# Title\nMore.\n");
        _repo.WriteFile("tests/Diffview.Tests/Fixtures/Helper.cs", "a\n");
        _repo.WriteFile("tests/Diffview.Tests/FooTests.cs", "a\nb\n");
        _repo.WriteFile("web/src/App.tsx", "a\n");
        File.WriteAllBytes(Path.Combine(_repo.RepositoryPath, "logo.png"), [0, 1, 2]);
        _repo.WriteFile("src/Diffview/Git/Reader.cs", "a\nb\nc\n");
        // A rename is shown with both paths and classified by its new one.
        _repo.Git.Run("mv", "src/Diffview/Output/Old.cs", "src/Diffview/Git/Renamed.cs");
        _repo.WriteFile("src/Diffview/Git/Renamed.cs", "one\ntwo\nTHREE\nfour\nfive\n");
        _repo.Commit("feat: change one file per category", "Input of the review map.");
        // `|` is not allowed in a Windows file name: the file only exists in the index, and Git for
        // Windows only accepts such a path there with core.protectNTFS off (on by default).
        _repo.Git.Run("config", "core.protectNTFS", "false");
        var blob = _repo.Git.Run("hash-object", "-w", "README.md").Trim();
        _repo.Git.Run("update-index", "--add", "--cacheinfo", $"100644,{blob},tools/a|b.txt");
        _repo.Git.Run("commit", "--message", "chore: add a file", "--message", "Its path needs escaping.");

        var (exitCode, output, error) = RunReviewMap("--files", "main");

        Assert.True(exitCode == 0, error);
        // The output without --files comes first, unchanged.
        var (_, summary, _) = RunReviewMap("main");
        Assert.StartsWith(summary, output, StringComparison.Ordinal);
        Assert.Equal(
            """

            | File | Category | Added | Deleted |
            | --- | --- | ---: | ---: |
            | `src/Diffview/Git/Reader.cs` | critical | 3 | 0 |
            | `src/Diffview/Output/Old.cs` → `src/Diffview/Git/Renamed.cs` | critical | 1 | 1 |
            | `logo.png` | unclassified | binary | binary |
            | `tools/a\|b.txt` | unclassified | 2 | 0 |
            | `web/src/App.tsx` | production | 1 | 0 |
            | `tests/Diffview.Tests/FooTests.cs` | test | 2 | 0 |
            | `tests/Diffview.Tests/Fixtures/Helper.cs` | fixture | 1 | 0 |
            | `README.md` | docs-config | 1 | 0 |
            | `web/package-lock.json` | lockfiles | 2 | 0 |

            """.ReplaceLineEndings("\n"),
            output[summary.Length..]);
    }

    [Fact]
    public void ListsNoFileWhenTheBranchHasNoChange()
    {
        _repo.WriteFile("README.md", "# Title\n");
        _repo.Commit("chore: initial commit", "Nothing changes after it.");

        var (exitCode, output, error) = RunReviewMap("--files", "main");

        Assert.True(exitCode == 0, error);
        Assert.EndsWith(
            "Volume (lockfiles excluded): 0 changed lines.\n\n| File | Category | Added | Deleted |\n| --- | --- | ---: | ---: |\n",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAnArgumentAfterTheBase()
    {
        _repo.WriteFile("README.md", "# Title\n");
        _repo.Commit("chore: initial commit", "Something to compare with.");

        var (exitCode, output, error) = RunReviewMap("main", "--files");

        Assert.Equal(2, exitCode);
        Assert.Empty(output);
        Assert.Contains("usage: scripts/review-map [--files] [base]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void FailsWhenTheBaseDoesNotExist()
    {
        _repo.WriteFile("README.md", "# Title\n");
        _repo.Commit("chore: initial commit", "Something to compare with.");

        var (exitCode, output, error) = RunReviewMap("missing-branch");

        Assert.NotEqual(0, exitCode);
        Assert.Empty(output);
        Assert.Contains("missing-branch", error, StringComparison.Ordinal);
    }

    // The test project copies scripts/review-map next to its binaries (Diffview.Tests.csproj).
    private (int ExitCode, string Output, string Error) RunReviewMap(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(BashPath())
        {
            WorkingDirectory = _repo.RepositoryPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // The arrow of a renamed file is UTF-8, whatever the console code page on Windows.
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "scripts", "review-map"));
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        // Git ignores the machine configuration and finds the test repository, not one named by the
        // environment (a Git hook running the tests sets GIT_DIR).
        foreach (var (name, value) in _repo.IsolatedEnvironment)
        {
            startInfo.Environment[name] = value;
        }
        startInfo.Environment.Remove("GIT_DIR");
        startInfo.Environment.Remove("GIT_WORK_TREE");
        startInfo.Environment.Remove("GIT_INDEX_FILE");

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("scripts/review-map did not exit within one minute.");
        }
        return (process.ExitCode, output, error.Result);
    }

    // On Windows, `bash` alone can resolve to the WSL launcher of System32: use the bash of Git for
    // Windows, whose exec path is <root>/mingw64/libexec/git-core and whose bash is <root>/bin/bash.exe.
    internal static string BashPath()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "bash";
        }
        var execPath = new GitRunner(AppContext.BaseDirectory).Run("--exec-path").Trim();
        return Path.GetFullPath(Path.Combine(execPath, "..", "..", "..", "bin", "bash.exe"));
    }
}
