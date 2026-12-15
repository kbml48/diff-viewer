using Diffview.Tests.Git;
using static Diffview.Tests.Fixtures.DiffviewProcess;

namespace Diffview.Tests;

public class ReportTemplateCommandTests
{
    // The base configuration skips security-scan, so the template must leave it out.
    private const string ConfigWithASkip =
        "version: 1\nsteps:\n  format: f\n  build: b\n  static-analysis: s\n  test: t\n  security-scan:\n    skip: no network\n";

    // main holds the configuration; feature adds one commit, whose sha is returned.
    private static string CreateBranch(TestRepo repo, string config)
    {
        repo.WriteFile(".diffview.yml", config);
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        return repo.Commit("feat: add a file", "Commit of the branch.");
    }

    private static string ExpectedTemplate(string sha, string baseName) =>
        "{\n"
        + "  \"diffview\": 1,\n"
        + $"  \"sha\": \"{sha}\",\n"
        + $"  \"base\": \"{baseName}\",\n"
        + "  \"agent\": \"TODO\",\n"
        + "  \"steps\": [\n"
        + "    {\n      \"name\": \"format\",\n      \"status\": \"TODO\"\n    },\n"
        + "    {\n      \"name\": \"build\",\n      \"status\": \"TODO\"\n    },\n"
        + "    {\n      \"name\": \"static-analysis\",\n      \"status\": \"TODO\"\n    },\n"
        + "    {\n      \"name\": \"test\",\n      \"status\": \"TODO\"\n    },\n"
        + "    {\n      \"name\": \"code-review\",\n      \"status\": \"TODO\",\n      \"summary\": \"TODO\"\n    }\n"
        + "  ]\n"
        + "}\n";

    [Fact]
    public void PrintsOnlyTheSkeletonOfTheTipWithoutSkippedStepsAndTellsWhereToSaveIt()
    {
        using var repo = new TestRepo();
        var sha = CreateBranch(repo, ConfigWithASkip);

        var (exitCode, output, error) = RunDiffview(repo.RepositoryPath, ["report", "--template"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(ExpectedTemplate(sha, "main"), output.ReplaceLineEndings("\n"));
        var commonDir = Path.GetFullPath(Path.Combine(repo.RepositoryPath, ".git"));
        Assert.Equal(
            $"Save the completed report as {Path.Combine(commonDir, "diffview", $"{sha}.json")}\n",
            error.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void UsesTheGivenBranchAndBaseAndReadsTheConfigurationAtTheBase()
    {
        using var repo = new TestRepo();
        CreateBranch(repo, ConfigWithASkip);
        repo.Git.Run("branch", "release", "main");
        // The reviewed tip no longer skips security-scan: the template must still follow the base.
        repo.WriteFile(".diffview.yml", ConfigWithASkip.Replace("security-scan:\n    skip: no network", "security-scan: c", StringComparison.Ordinal));
        var sha = repo.Commit("chore: run the security scan", "Changes .diffview.yml.");
        repo.Git.Run("switch", "main");

        var (exitCode, output, _) = RunDiffview(
            repo.RepositoryPath, ["report", "--template", sha, "--base", "release"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(ExpectedTemplate(sha, "release"), output.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void AnInvalidBaseConfigurationListsEveryProblemAndFails()
    {
        using var repo = new TestRepo();
        CreateBranch(repo, "version: 2\nsteps:\n  format: TODO\n");

        var (exitCode, output, error) = RunDiffview(repo.RepositoryPath, ["report", "--template"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.Contains("error: .diffview.yml: 'version' must be 1\n", error.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("error: .diffview.yml: step 'format' is not configured\n", error.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingBaseConfigurationFails()
    {
        using var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a file", "Commit of main.");

        var (exitCode, output, error) = RunDiffview(repo.RepositoryPath, ["report", "--template"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.StartsWith("error: .diffview.yml: missing on the base 'main'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnresolvableRangeFails()
    {
        using var repo = new TestRepo();
        CreateBranch(repo, ConfigWithASkip);

        var (exitCode, output, error) = RunDiffview(
            repo.RepositoryPath, ["report", "--template", "--base", "nowhere"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.Equal("error: The base 'nowhere' given with --base does not exist.\n", error.ReplaceLineEndings("\n"));
    }
}
