using Diffview.Configuration;

namespace Diffview.Tests.Configuration;

public class DiffviewConfigReaderTests
{
    private const string ValidSteps = "  format: f\n  build: b\n  static-analysis: s\n  test: t\n  security-scan: c\n";

    private static IReadOnlyList<string> Errors(string text) => DiffviewConfigReader.Parse(text).Errors;

    [Fact]
    public void TheConfigurationOfThisRepositoryIsValid()
    {
        var result = DiffviewConfigReader.Parse(File.ReadAllText(".diffview.yml"));

        Assert.Empty(result.Errors);
        Assert.Equal(DiffviewConfig.AllSteps, result.RequiredSteps);
        Assert.Equal("scripts/check build", result.Config!.Steps[1].Command);
    }

    [Fact]
    public void TheTemplateFailsOnceForEachStepStillTodo()
    {
        Assert.Equal(
            DiffviewConfig.ConfigurableSteps.Select(step => $"step '{step}' is not configured"),
            Errors(File.ReadAllText("templates/diffview.yml")));
    }

    [Fact]
    public void ASkippedStepIsNotRequiredAndKeepsItsReason()
    {
        var config = DiffviewConfigReader.Parse(
            "version: 1\nsteps:\n  format: f\n  build:\n    skip: \" Python project \"\n  static-analysis: s\n  test: t\n  security-scan: c\n").Config!;

        Assert.Equal(new StepConfig("build", null, "Python project"), config.Steps[1]);
        Assert.Equal(["format", "static-analysis", "test", "security-scan", "code-review"], config.RequiredSteps);
    }

    [Theory]
    [InlineData("version: [1\n", "invalid YAML")]
    [InlineData("version: 1\nversion: 1\nsteps:\n" + ValidSteps, "invalid YAML")]
    [InlineData("version: 1\n!!str version: 2\nsteps:\n" + ValidSteps, "duplicate key 'version'")]
    [InlineData("version: 1\nsteps:\n" + ValidSteps + "  !!str build: TODO\n", "duplicate key 'build'")]
    [InlineData("", "must be one YAML mapping")]
    [InlineData("- version\n", "must be one YAML mapping")]
    [InlineData("version: 1\n---\nversion: 1\n", "must be one YAML mapping")]
    [InlineData("steps:\n" + ValidSteps, "'version' must be 1")]
    [InlineData("version: 2\nsteps:\n" + ValidSteps, "'version' must be 1")]
    [InlineData("version: 1\nsteps:\n" + ValidSteps + "extra: 1\n", "unknown key 'extra'")]
    [InlineData("version: 1\nsteps: [format]\n", "'steps' must map each of")]
    [InlineData("version: 1\nsteps:\n" + ValidSteps + "  lint: l\n", "unknown step 'lint'")]
    [InlineData("version: 1\nsteps:\n" + ValidSteps + "  code-review: r\n", "step 'code-review' cannot be configured: it is always required")]
    [InlineData("version: 1\nsteps:\n  format: f\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is missing")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: skip\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is skipped without a reason")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: { skip: \" \" }\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is skipped without a reason")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: { skip: r, other: 1 }\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' must be a command or `skip: <reason>`")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build:\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' must be a command or `skip: <reason>`")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: ~\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' must be a command or `skip: <reason>`")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: todo\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is not configured")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: Skip\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is skipped without a reason")]
    [InlineData("version: 1\nsteps:\n  format: f\n  build: { skip: null }\n  static-analysis: s\n  test: t\n  security-scan: c\n", "step 'build' is skipped without a reason")]
    public void AnInvalidConfigurationHasNoConfigAndRequiresEveryStep(string text, string expectedError)
    {
        var result = DiffviewConfigReader.Parse(text);

        Assert.Null(result.Config);
        Assert.StartsWith(expectedError, Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(DiffviewConfig.AllSteps, result.RequiredSteps);
    }

    [Fact]
    public void QuotedOrTaggedKeysAndQuotedNullsAreReadAsText()
    {
        var config = DiffviewConfigReader.Parse(
            "\"version\": 1\n!!str steps:\n  format: f\n  build: \"null\"\n  static-analysis: s\n  test: t\n  security-scan: c\n").Config!;

        Assert.Equal("null", config.Steps[1].Command);
    }

    [Fact]
    public void EveryProblemIsReportedAtOnce()
    {
        Assert.Equal(
            ["'version' must be 1", "unknown step 'lint'", "step 'build' is not configured", "step 'test' is missing", "step 'security-scan' is missing"],
            Errors("version: 0\nsteps:\n  lint: l\n  format: f\n  build: TODO\n  static-analysis: s\n"));
    }
}
