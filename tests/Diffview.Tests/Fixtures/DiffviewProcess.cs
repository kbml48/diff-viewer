using System.Diagnostics;
using Diffview.Tests.Git;

namespace Diffview.Tests.Fixtures;

// End-to-end tests: the real diffview process, whose working directory decides the repository.
internal static class DiffviewProcess
{
    // Runs the diffview assembly copied next to the tests by the project reference, through the
    // `dotnet` host on the PATH (the apphost may not find the runtime on every machine).
    // environment: variables added to the process, e.g. TestRepo.IsolatedEnvironment.
    public static (int ExitCode, string Output, string Error) RunDiffview(
        string workingDirectory, string[] args, IReadOnlyDictionary<string, string>? environment = null)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "diffview.dll"));
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }
        // Git must not find a repository above the test directories (the temporary folder could be in one).
        startInfo.Environment["GIT_CEILING_DIRECTORIES"] = TestRepo.TestsRoot;
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        using var process = Process.Start(startInfo)!;
        // Both streams are read asynchronously: a blocking read would wait for a hung process forever.
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        // A hung diffview or git fails the test instead of blocking the whole run.
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"diffview {string.Join(' ', args)} did not exit within one minute.");
        }
        return (process.ExitCode, output.Result, error.Result);
    }

    public static (int ExitCode, string Output, string Error) RunDiffview(string workingDirectory, params string[] args) =>
        RunDiffview(workingDirectory, args, environment: null);
}
