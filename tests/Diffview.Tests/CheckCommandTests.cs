using Diffview.Git;
using Diffview.Model;
using Diffview.Tests.Git;
using static Diffview.Tests.Fixtures.DiffviewProcess;

namespace Diffview.Tests;

public class CheckCommandTests
{
    private static readonly Review _review = new(
        new ReviewRange("feature", "b", "main", "a", "a", "/common"), [], [], new NoFiles());

    // A .diffview.yml without problem, so that the base passes the config analysis.
    private const string ValidConfig =
        "version: 1\nsteps:\n  format: f\n  build: b\n  static-analysis: s\n  test: t\n  security-scan: c\n";

    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private sealed class FakeAnalysis(string id, params Finding[] findings) : IAnalysis
    {
        public string Id => id;

        public AnalysisResult Run(Review review) => new(id, findings);
    }

    private static (int ExitCode, string Output) Run(params IAnalysis[] analyses)
    {
        using var output = new StringWriter();
        var exitCode = CheckCommand.Run(_review, analyses, output);
        return (exitCode, output.ToString());
    }

    [Fact]
    public void WarningsAloneSucceedAndFindingsArePrintedStrongWarningsFirst()
    {
        var (exitCode, output) = Run(
            new FakeAnalysis("first", new Finding(Severity.Info, "an info"), new Finding(Severity.Warning, "a warning", "a.cs")),
            new FakeAnalysis("second", new Finding(Severity.StrongWarning, "a control file", ".diffview.yml")));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(
            "Reviewing feature against main.\n"
            + "STRONG WARNING [second] .diffview.yml: a control file\n"
            + "WARNING [first] a.cs: a warning\n"
            + "INFO [first] an info\n"
            + "Verdict: pass\n",
            output.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void AFailureFailsTheCheckAndIsPrintedAfterStrongWarnings()
    {
        var (exitCode, output) = Run(
            new FakeAnalysis("first", new Finding(Severity.Warning, "a warning"), new Finding(Severity.Failure, "too big")),
            new FakeAnalysis("second", new Finding(Severity.StrongWarning, "a control file")));

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Equal(
            ["STRONG WARNING [second] a control file", "FAILURE [first] too big", "WARNING [first] a warning", "Verdict: fail"],
            output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)[1..]);
    }

    [Fact]
    public void WithoutAnalysisTheCheckSucceeds()
    {
        var (exitCode, output) = Run();

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal("Reviewing feature against main.\nVerdict: pass\n", output.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void RealProcessRunsTheRegisteredAnalysesAndPrintsTheVerdict()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.WriteFile(".diffview.yml", ValidConfig);
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        repo.WriteExecutionReport(repo.Commit("feat: add another file", "Commit of the branch."));

        var (exitCode, output, error) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        // Only the lines this test depends on: each analysis added to the registry adds its own.
        var lines = output.ReplaceLineEndings("\n").Split('\n');
        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal("Reviewing feature against main.", lines[0]);
        Assert.Contains("INFO [volume] 1 changed line (lockfiles excluded): comfortable review (<= 200).", lines);
        Assert.Equal(["Verdict: pass", ""], lines[^2..]);
        Assert.Empty(error);
    }

    [Fact]
    public void RealProcessFlagsAControlFileWithoutFailing()
    {
        using var repo = new TestRepo();
        // A valid configuration at the base, so that the config analysis passes.
        repo.WriteFile(".diffview.yml", ValidConfig);
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile(".diffview.yml", ValidConfig.Replace("build: b", "build: b2", StringComparison.Ordinal));
        // The body cites the file, as the flagged-files-cited analysis requires.
        repo.WriteExecutionReport(repo.Commit("chore: change the build command", "Changes .diffview.yml."));

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains(
            "STRONG WARNING [flagged-files] .diffview.yml: Control file (diffview configuration).\n",
            output.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessFailsWithoutAnExecutionReport()
    {
        using var repo = new TestRepo();
        repo.WriteFile(".diffview.yml", ValidConfig);
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        var tip = repo.Commit("feat: add another file", "Commit of the branch.");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Contains($"FAILURE [contract] contract not met: no execution report for the tip {tip}", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessFailsOnAnUncitedFlaggedFile()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("Dockerfile", "FROM scratch\n");
        repo.Commit("build: add the container image", "Commit of the branch.");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Contains("FAILURE [flagged-files-cited] Dockerfile: Flagged file not cited", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessFailsOnAVagueCommitOfTheBranch()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        var sha = repo.Commit("fix: wip", "Commit of the branch.");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Contains($"FAILURE [readability] {sha[..7]} \"fix: wip\": the summary ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessFailsOnAStepStillTodoInTheConfigurationOfTheBase()
    {
        using var repo = new TestRepo();
        repo.WriteFile(".diffview.yml", ValidConfig.Replace("build: b", "build: TODO", StringComparison.Ordinal));
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        repo.Commit("feat: add another file", "Commit of the branch.");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Contains("FAILURE [config] .diffview.yml: step 'build' is not configured\n", output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessFailsOnACommitWhoseBodyIsOnlyTrailers()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        var sha = repo.Commit("feat: add another file", "Risk: b.txt");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.CheckFailed, exitCode);
        Assert.Contains($"FAILURE [readability] {sha[..7]} \"feat: add another file\": the body ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnalysisReturningAnotherIdIsABug()
    {
        Assert.Throws<InvalidOperationException>(() => Run(new RenamingAnalysis(new FakeAnalysis("declared"), "returned")));
    }

    private sealed class RenamingAnalysis(IAnalysis inner, string returnedId) : IAnalysis
    {
        public string Id => inner.Id;

        public AnalysisResult Run(Review review) => inner.Run(review) with { Id = returnedId };
    }

    [Fact]
    public void LineBreaksAndControlCharactersInAFindingAreNotPrinted()
    {
        var (_, output) = Run(new FakeAnalysis("first", new Finding(Severity.Info, "two\nlines\u001b[2K", "odd\r\npath")));

        Assert.Contains("INFO [first] odd path: two lines [2K\n", output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessReviewsTheBranchAndBaseGivenOnTheCommandLine()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.WriteFile(".diffview.yml", ValidConfig);
        repo.Commit("Add a file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        repo.WriteExecutionReport(repo.Commit("feat: add another file", "Commit of the branch."));
        repo.Git.Run("switch", "main");
        repo.Git.Run("branch", "other");

        var (exitCode, output, _) = RunDiffview(repo.RepositoryPath, ["check", "feature", "--base", "other"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.StartsWith("Reviewing feature against other.\n", output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void RealProcessOutsideAGitRepositoryReportsAnErrorWithExitCode2()
    {
        using var repo = new TestRepo();

        var (exitCode, output, error) = RunDiffview(repo.CreateDirectoryOutsideRepository(), ["check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.StartsWith("error: Cannot use ", error, StringComparison.Ordinal);
    }
}
