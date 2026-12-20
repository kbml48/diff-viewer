using System.Diagnostics;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/deviation-comments with bash. The spec-review agent may run it followed by any
// text: the script must reject everything but an issue number before calling gh.
public sealed class DeviationCommentsScriptTests
{
    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("12a")]
    [InlineData("-R")]
    [InlineData("1", "--comments")]
    [InlineData("1; gh issue view 1 --comments")]
    public void RejectsAnythingButAnIssueNumber(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(ReviewMapScriptTests.BashPath())
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "scripts", "deviation-comments"));
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        // Without gh on the PATH, an argument that got through would fail with another exit code.
        startInfo.Environment["PATH"] = "/nonexistent";

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.Equal(2, process.ExitCode);
        Assert.Empty(output);
        Assert.Equal("usage: scripts/deviation-comments <issue number>", error.Trim());
    }
}
