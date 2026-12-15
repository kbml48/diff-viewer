using System.Diagnostics;
using Diffview.Tests.Git;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/mutation --patterns with bash on a temporary repository: the spans given to
// Stryker, without running Stryker (minutes).
public sealed class MutationScriptTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void GivesOneCharacterSpanPerBlockOfAddedOrModifiedLines()
    {
        // A BOM, a 2-byte and a 4-byte UTF-8 character: Stryker counts UTF-16 code units after the BOM,
        // so line 2 starts at 7 ("// é😀\n"), not at 13 (bytes).
        _repo.WriteFile("src/App/Multi.cs", "\uFEFF// é😀\nb\nc\nd\ne\n");
        _repo.WriteFile("src/App/Deleted.cs", "one\ntwo\nthree\n");
        _repo.WriteFile("src/App/Crlf.cs", "first\r\nsecond\r\nthird\r\n");
        _repo.WriteFile("src/App/Old.cs", "1\n2\n3\n4\n5\n");
        _repo.WriteFile("src/App/notes.txt", "a\n");
        _repo.WriteFile("tests/App.Tests/Tests.cs", "a\n");
        _repo.Commit("chore: initial commit", "Base of the branch.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("src/App/Multi.cs", "\uFEFF// é😀\nB\nc\nd\nE\nf\n");
        _repo.WriteFile("src/App/Deleted.cs", "one\nthree\n");
        // No newline at the end: the span ends with the file.
        _repo.WriteFile("src/App/Added.cs", "x\ny");
        // A renamed file: only its modified line, positions in the new file.
        _repo.Git.Run("mv", "src/App/Old.cs", "src/App/Renamed.cs");
        _repo.WriteFile("src/App/Renamed.cs", "1\n2\nTHREE\n4\n5\n");
        _repo.WriteFile("src/App/notes.txt", "b\n");
        _repo.WriteFile("tests/App.Tests/Tests.cs", "b\n");
        _repo.Commit("feat: change the sources", "Input of the mutation spans.");
        // Uncommitted changes are mutated too; a CR is a character of its own.
        _repo.WriteFile("src/App/Crlf.cs", "first\r\nSECOND\r\nthird\r\n");

        var (exitCode, output, error) = RunMutation("--patterns", "main");

        Assert.True(exitCode == 0, error);
        Assert.Equal(
            """
            **/src/App/Added.cs{0..3}
            **/src/App/Crlf.cs{7..15}
            **/src/App/Multi.cs{7..9}
            **/src/App/Multi.cs{13..17}
            **/src/App/Renamed.cs{4..10}

            """.ReplaceLineEndings("\n"),
            output);
    }

    [Fact]
    public void MutatesNothingWhenNoLineIsAddedOrModified()
    {
        _repo.WriteFile("src/App/Deleted.cs", "one\ntwo\n");
        _repo.Commit("chore: initial commit", "Base of the branch.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("src/App/Deleted.cs", "one\n");
        _repo.Commit("refactor: delete a line", "Nothing left to mutate.");

        var (patternsExitCode, patterns, _) = RunMutation("--patterns", "main");
        var (exitCode, output, error) = RunMutation("main");

        Assert.Equal(0, patternsExitCode);
        Assert.Empty(patterns);
        Assert.True(exitCode == 0, error);
        Assert.Equal(
            "### Mutation testing (no threshold)\n\nNo C# line of src/ added or modified since main: nothing to mutate.\n",
            output);
    }

    // The test project copies scripts/mutation next to its binaries (Diffview.Tests.csproj).
    private (int ExitCode, string Output, string Error) RunMutation(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(ReviewMapScriptTests.BashPath())
        {
            WorkingDirectory = _repo.RepositoryPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "scripts", "mutation"));
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        // Same isolation as ReviewMapScriptTests: the test repository, not one named by the environment.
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
            Assert.Fail("scripts/mutation did not exit within one minute.");
        }
        return (process.ExitCode, output, error.Result);
    }
}
