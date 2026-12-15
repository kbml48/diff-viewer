using System.Text.Json;
using Diffview.Git;
using Diffview.Model;
using Diffview.Tests.Git;
using static Diffview.Tests.Fixtures.DiffviewProcess;

namespace Diffview.Tests;

public class SummaryCommandTests
{
    private static readonly Review _review = new(
        new ReviewRange("feature", "b", "main", "a", "m", "/common"),
        [
            new ChangedFile("new.cs", "old.cs", ChangeStatus.Renamed, 2, 1, false, 10),
            new ChangedFile("logo.png", null, ChangeStatus.Added, 0, 0, true, 100),
        ],
        [],
        new NoFiles());

    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private sealed class FakeAnalysis(string id, object? details, params Finding[] findings) : IAnalysis
    {
        public string Id => id;

        public AnalysisResult Run(Review review) => new(id, findings, details);
    }

    private sealed record FakeDetails(int Lines, Severity Worst);

    private static readonly IAnalysis[] _failingAnalyses =
    [
        new FakeAnalysis("first", new FakeDetails(3, Severity.Warning), new Finding(Severity.Warning, "a warning", "new.cs")),
        new FakeAnalysis("second", null, new Finding(Severity.Failure, "too big")),
    ];

    private static (int ExitCode, string Output) Run(bool json)
    {
        using var output = new StringWriter();
        var exitCode = SummaryCommand.Run(_review, _failingAnalyses, json, output);
        return (exitCode, output.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void TextIsTheOutputOfCheckAndAFailedVerdictStillSucceeds()
    {
        var (exitCode, output) = Run(json: false);

        using var checkOutput = new StringWriter();
        _ = CheckCommand.Run(_review, _failingAnalyses, checkOutput);
        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(checkOutput.ToString().ReplaceLineEndings("\n"), output);
        Assert.EndsWith("Verdict: fail\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void JsonHasTheDocumentedShapeAndAFailedVerdictStillSucceeds()
    {
        var (exitCode, output) = Run(json: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        var expected = """
            {
              "range": { "branch": "feature", "branchSha": "b", "base": "main", "baseSha": "a", "mergeBase": "m" },
              "verdict": "fail",
              "files": [
                { "path": "new.cs", "oldPath": "old.cs", "status": "renamed", "additions": 2, "deletions": 1, "isBinary": false },
                { "path": "logo.png", "oldPath": null, "status": "added", "additions": 0, "deletions": 0, "isBinary": true }
              ],
              "analyses": [
                {
                  "id": "first",
                  "findings": [ { "severity": "warning", "message": "a warning", "path": "new.cs" } ],
                  "details": { "lines": 3, "worst": "warning" }
                },
                {
                  "id": "second",
                  "findings": [ { "severity": "failure", "message": "too big", "path": null } ],
                  "details": null
                }
              ]
            }
            """;
        Assert.Equal(Compact(expected), Compact(output));
    }

    private static string Compact(string json) => JsonSerializer.Serialize(JsonElement.Parse(json));

    [Fact]
    public void RealProcessPrintsTheTextSummaryWithExitCode0EvenWhenTheVerdictFails()
    {
        using var repo = NewRepoWithAVagueCommit();

        var (exitCode, output, error) = RunDiffview(repo.RepositoryPath, ["summary"], repo.IsolatedEnvironment);

        var lines = output.ReplaceLineEndings("\n").Split('\n');
        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal("Reviewing feature against main.", lines[0]);
        Assert.Contains("INFO [volume] 1 changed line (lockfiles excluded): comfortable review (<= 200).", lines);
        Assert.Equal(["Verdict: fail", ""], lines[^2..]);
        Assert.Empty(error);
    }

    [Fact]
    public void RealProcessPrintsTheJsonSummaryOfTheBranchAndBaseGiven()
    {
        using var repo = NewRepoWithAVagueCommit();
        repo.Git.Run("switch", "main");
        var baseSha = repo.Git.Run("rev-parse", "main").Trim();

        var (exitCode, output, error) = RunDiffview(
            repo.RepositoryPath, ["summary", "feature", "--base", "main", "--json"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(error);
        var root = JsonElement.Parse(output);
        Assert.Equal("feature", root.GetProperty("range").GetProperty("branch").GetString());
        Assert.Equal(baseSha, root.GetProperty("range").GetProperty("mergeBase").GetString());
        Assert.Equal("fail", root.GetProperty("verdict").GetString());
        var file = Assert.Single(root.GetProperty("files").EnumerateArray());
        Assert.Equal("b.txt", file.GetProperty("path").GetString());
        Assert.Equal("added", file.GetProperty("status").GetString());
        var volume = root.GetProperty("analyses").EnumerateArray().Single(analysis => analysis.GetProperty("id").GetString() == "volume");
        Assert.Equal(1, volume.GetProperty("details").GetProperty("volume").GetInt32());
        // Read by humans too: no \u003C escape for the "<=" of the volume message.
        Assert.Contains("(<= 200)", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessOutsideAGitRepositoryReportsAnErrorWithExitCode2()
    {
        using var repo = new TestRepo();

        var (exitCode, output, error) = RunDiffview(repo.CreateDirectoryOutsideRepository(), ["summary", "--json"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.StartsWith("error: Cannot use ", error, StringComparison.Ordinal);
    }

    // A branch that fails `check` (vague commit summary) with one added file of one line.
    private static TestRepo NewRepoWithAVagueCommit()
    {
        var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        repo.Commit("fix: wip", "Commit of the branch.");
        return repo;
    }
}
