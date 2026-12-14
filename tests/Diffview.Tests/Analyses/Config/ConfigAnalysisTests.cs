using Diffview.Analyses.Config;
using Diffview.Git;
using Diffview.Model;
using Diffview.Tests.Git;

namespace Diffview.Tests.Analyses.Config;

public class ConfigAnalysisTests
{
    private const string ValidConfig =
        "version: 1\nsteps:\n  format: f\n  build: b\n  static-analysis: s\n  test: t\n  security-scan: c\n";

    private sealed class OneFile(string baseSha, string? content) : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => sha == baseSha && path == ".diffview.yml" ? content : null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private static AnalysisResult Run(string? configAtBase) =>
        new ConfigAnalysis().Run(new Review(
            new ReviewRange("feature", "tip", "main", "base", "base", "/common"), [], [], new OneFile("base", configAtBase)));

    [Fact]
    public void AValidConfigurationHasNoFinding()
    {
        var result = Run(ValidConfig);

        Assert.Equal("config", result.Id);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void EachProblemIsOneFailureAboutTheFile()
    {
        var result = Run(ValidConfig.Replace("build: b", "build: TODO", StringComparison.Ordinal).Replace("test: t", "test: TODO", StringComparison.Ordinal));

        Assert.Equal(
            [new Finding(Severity.Failure, "step 'build' is not configured", ".diffview.yml"),
             new Finding(Severity.Failure, "step 'test' is not configured", ".diffview.yml")],
            result.Findings);
    }

    [Fact]
    public void AMissingFileAtTheBaseIsAFailure()
    {
        var finding = Assert.Single(Run(null).Findings);

        Assert.Equal(Severity.Failure, finding.Severity);
        Assert.StartsWith("missing on the base 'main'", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ValidConfig, "version: 2\n", false)]
    [InlineData("version: 2\n", ValidConfig, true)]
    public void OnlyTheConfigurationOfTheBaseCounts(string atBase, string inBranch, bool fails)
    {
        using var repo = new TestRepo();
        repo.WriteFile(".diffview.yml", atBase);
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile(".diffview.yml", inBranch);
        repo.Commit("chore: change the configuration", "Commit of the branch.");

        var result = new ConfigAnalysis().Run(Review.Load(repo.Git, null, null));

        Assert.Equal(fails, result.Findings.Count > 0);
    }
}
