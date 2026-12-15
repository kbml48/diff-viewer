using Diffview.Analyses.Contract;
using Diffview.Model;
using Diffview.Report;
using Diffview.Tests.Git;

namespace Diffview.Tests.Analyses.Contract;

public class ContractAnalysisTests
{
    private const string ConfigSkippingTest =
        "version: 1\nsteps:\n  format: f\n  build: b\n  static-analysis: s\n  test:\n    skip: no tests yet\n  security-scan: c\n";

    // A repository whose base holds `config` and whose branch has one commit; returns that tip.
    private static string Branch(TestRepo repo, string config = ConfigSkippingTest)
    {
        repo.WriteFile(".diffview.yml", config);
        repo.Commit("Add the configuration", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("b.txt", "b\n");
        return repo.Commit("feat: add a file", "Commit of the branch.");
    }

    private static AnalysisResult Run(TestRepo repo) => new ContractAnalysis().Run(Review.Load(repo.Git, null, null));

    private static string Step(string name, string extra = "") => $$"""{ "name": "{{name}}", "status": "ok"{{extra}} }""";

    [Fact]
    public void ACompleteReportPassesAndItsStepsAreDetailedInTheContractOrder()
    {
        using var repo = new TestRepo();
        var tip = Branch(repo);
        // test is skipped by the base: listing it in the report does not make it ok.
        repo.WriteExecutionReport(tip, Step("code-review", """, "summary": "no finding" """), Step("format", """, "durationMs": 3.0, "command": "f" """),
            Step("build"), Step("static-analysis"), Step("test"), Step("security-scan"));

        var result = Run(repo);

        Assert.Equal("contract", result.Id);
        Assert.Empty(result.Findings);
        var details = Assert.IsType<ContractDetails>(result.Details);
        Assert.True(details.ReportPresent);
        Assert.Equal("test", details.Agent);
        Assert.Equal(
            [new ContractStep("format", ContractStepStatus.Ok, null, "f", 3m, null, null),
             new ContractStep("build", ContractStepStatus.Ok, null, null, null, null, null),
             new ContractStep("static-analysis", ContractStepStatus.Ok, null, null, null, null, null),
             new ContractStep("test", ContractStepStatus.Skip, "no tests yet", null, null, null, null),
             new ContractStep("security-scan", ContractStepStatus.Ok, null, null, null, null, null),
             new ContractStep("code-review", ContractStepStatus.Ok, null, null, null, null, "no finding")],
            details.Steps);
    }

    [Fact]
    public void AMissingReportIsOneFailureAndEveryRequiredStepIsMissing()
    {
        using var repo = new TestRepo();
        var tip = Branch(repo);

        var result = Run(repo);

        var finding = Assert.Single(result.Findings);
        Assert.Equal(new Finding(Severity.Failure, $"contract not met: no execution report for the tip {tip}: write <git-common-dir>/diffview/{tip}.json"), finding);
        var details = Assert.IsType<ContractDetails>(result.Details);
        Assert.False(details.ReportPresent);
        Assert.Null(details.Agent);
        Assert.Equal(
            ["Missing", "Missing", "Missing", "Skip", "Missing", "Missing"],
            details.Steps.Select(step => step.Status.ToString()));
    }

    [Theory]
    [InlineData("{ \"diffview\": 1,", "is not valid JSON: ")]
    [InlineData("{ \"diffview\": 1, \"diffview\": 1 }", "is not valid JSON: ")]
    [InlineData("""{ "diffview": 1, "sha": "{tip}", "base": "main", "agent": "a", "steps": [{ "name": "code-review", "status": "ko" }] }""",
        "does not match the schema of `diffview report --schema`: /steps/0/status ")]
    [InlineData("""{ "diffview": 1, "sha": "{base}", "base": "main", "agent": "a", "steps": [{ "name": "code-review", "status": "ok" }] }""",
        "is about {base}, not the tip {tip}")]
    public void AnInvalidOrStaleReportIsOneFailureCitingTheCause(string content, string cause)
    {
        using var repo = new TestRepo();
        var tip = Branch(repo);
        var baseSha = repo.Git.Run("rev-parse", "main").Trim();
        repo.WriteFile($".git/diffview/{tip}.json", content.Replace("{tip}", tip, StringComparison.Ordinal).Replace("{base}", baseSha, StringComparison.Ordinal));

        var result = Run(repo);

        var finding = Assert.Single(result.Findings);
        Assert.StartsWith(
            $"contract not met: the execution report diffview/{tip}.json {cause.Replace("{tip}", tip, StringComparison.Ordinal).Replace("{base}", baseSha, StringComparison.Ordinal)}",
            finding.Message,
            StringComparison.Ordinal);
        var details = Assert.IsType<ContractDetails>(result.Details);
        Assert.True(details.ReportPresent);
        Assert.Null(details.Agent);
        Assert.DoesNotContain(details.Steps, step => step.Status == ContractStepStatus.Ok);
    }

    [Fact]
    public void AnInvalidConfigurationRequiresAllSixStepsAndEachMissingOneIsAFailure()
    {
        using var repo = new TestRepo();
        var tip = Branch(repo, ConfigSkippingTest.Replace("format: f", "format: TODO", StringComparison.Ordinal));
        // The schema already requires code-review; skipped by the invalid configuration, test is required too.
        repo.WriteExecutionReport(tip, Step("format"), Step("static-analysis"), Step("security-scan"), Step("code-review"));

        var result = Run(repo);

        Assert.Equal(
            [new Finding(Severity.Failure, "contract not met: step 'build' is missing from the execution report"),
             new Finding(Severity.Failure, "contract not met: step 'test' is missing from the execution report")],
            result.Findings);
    }

    [Fact]
    public void TheReportOfTheTipIsReadInTheCommonDirectoryFromAWorktree()
    {
        using var repo = new TestRepo();
        repo.WriteFile(".diffview.yml", ConfigSkippingTest);
        repo.Commit("Add the configuration", "Commit of main.");
        var worktree = repo.GitAt(repo.AddWorktree("feature"));
        File.WriteAllText(Path.Combine(worktree.WorkingDirectory, "b.txt"), "b\n");
        worktree.Run("add", "b.txt");
        worktree.Run("commit", "--message", "feat: add a file", "--message", "Commit of the branch.");
        repo.WriteExecutionReport(worktree.Run("rev-parse", "HEAD").Trim());

        var result = new ContractAnalysis().Run(Review.Load(worktree, null, null));

        Assert.Empty(result.Findings);
    }

    [Fact]
    public void TheExampleOfTheSpecificationIsAValidReport()
    {
        // SPEC-V1.md, "Rapport d'exécution", with a full sha instead of its abbreviation.
        var example = $$"""
            {
              "diffview": 1,
              "sha": "{{new string('3', 40)}}",
              "base": "main",
              "agent": "opencode",
              "steps": [
                { "name": "format",          "status": "ok" },
                { "name": "build",           "status": "ok" },
                { "name": "static-analysis", "status": "ok" },
                { "name": "test",            "status": "ok" },
                { "name": "security-scan",   "status": "ok" },
                { "name": "code-review",     "status": "ok", "summary": "Aucun point bloquant ; 2 remarques mineures traitées." }
              ]
            }
            """;

        var read = ExecutionReportReader.Parse(example);

        Assert.Null(read.Error);
        Assert.Equal(6, read.Report?.Steps.Count);
    }

    [Fact]
    public void AVersionWrittenAsADecimalIsValidAsTheSchemaComparesNumbersByValue()
    {
        var read = ExecutionReportReader.Parse(
            $$"""{ "diffview": 1.0, "sha": "{{new string('3', 40)}}", "base": "main", "agent": "a", "steps": [{ "name": "code-review", "status": "ok" }] }""");

        Assert.Null(read.Error);
    }
}
