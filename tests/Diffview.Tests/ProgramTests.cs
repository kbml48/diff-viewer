namespace Diffview.Tests;

public class ProgramTests
{
    [Fact]
    public void VersionOptionPrintsTheVersionAndSucceeds()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = Program.Run(["--version"], output, error);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9a-f]+)?$", output.ToString().TrimEnd());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public void UnknownArgumentsPrintUsageAndFail()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = Program.Run(["--unknown"], output, error);

        Assert.Equal(3, exitCode);
        Assert.Empty(output.ToString());
        Assert.Contains("Usage: diffview", error.ToString(), StringComparison.Ordinal);
    }
}
