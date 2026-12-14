namespace Diffview.Tests;

public class ProgramTests
{
    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = Program.Run(args, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public void VersionOptionPrintsTheVersionAndSucceeds()
    {
        var (exitCode, output, error) = Run("--version");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9a-f]+)?$", output.TrimEnd());
        Assert.Empty(error);
    }

    [Fact]
    public void HelpGoesToTheStandardOutputAndSaysSubcommandsWinOverBranches()
    {
        var (exitCode, output, error) = Run("--help");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("A subcommand name is always read as the command, never as a branch", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Theory]
    [InlineData]
    [InlineData("feature/x")]
    [InlineData("feature/x", "--base", "main", "--port", "8080", "--no-open")]
    [InlineData("summary")]
    [InlineData("summary", "feature/x", "--base", "main", "--json")]
    [InlineData("check")]
    [InlineData("check", "feature/x", "--base", "main")]
    [InlineData("report", "--template")]
    [InlineData("report", "--template", "feature/x", "--base", "main")]
    [InlineData("report", "--schema")]
    [InlineData("init")]
    public void RecognizedCommandsAreNotImplementedYet(params string[] args)
    {
        var (exitCode, output, error) = Run(args);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.Equal("not implemented yet", error.TrimEnd());
    }

    [Theory]
    [InlineData("--unknown")]
    [InlineData("check", "--unknown")]
    [InlineData("feature/x", "extra")]
    [InlineData("--port")]
    [InlineData("--port", "abc")]
    [InlineData("--port", "-1")]
    [InlineData("--port", "0")]
    [InlineData("--port", "65536")]
    [InlineData("summary", "--port", "8080")]
    [InlineData("init", "feature/x")]
    [InlineData("report")]
    [InlineData("report", "--template", "--schema")]
    [InlineData("report", "--schema", "feature/x")]
    [InlineData("report", "--schema", "--base", "main")]
    public void InvalidArgumentsPrintTheErrorAndHelpOnStderrAndFail(params string[] args)
    {
        var (exitCode, output, error) = Run(args);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.Contains("Usage:", error, StringComparison.Ordinal);
        Assert.DoesNotContain("not implemented yet", error, StringComparison.Ordinal);
    }

    [Fact]
    public void SubcommandNameWinsOverABranchName()
    {
        // As a branch of the default command, `check` would accept --port: as the `check` command, it does not.
        var (exitCode, _, error) = Run("check", "--port", "8080");

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Contains("--port", error, StringComparison.Ordinal);
        Assert.DoesNotContain("not implemented yet", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DoubleDashReadsASubcommandNameAsABranch()
    {
        // --port is only accepted by the default command: `check` after `--` is its branch.
        var (exitCode, _, error) = Run("--port", "8080", "--", "check");

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Equal("not implemented yet", error.TrimEnd());
    }

    [Fact]
    public void ReportWithoutModeExplainsTheExpectedOptions()
    {
        var (_, _, error) = Run("report");

        Assert.Contains("exactly one of --template or --schema", error, StringComparison.Ordinal);
    }
}
