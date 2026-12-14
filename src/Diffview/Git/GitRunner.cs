using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Diffview.Git;

// The only way diffview calls Git (SPEC-V1.md, "Accès Git"): the `git` binary in a subprocess,
// never through a shell, for read-only commands. diffview must never run code from the reviewed
// repository, so every call carries the options below.
internal sealed class GitRunner(
    string workingDirectory,
    string gitExecutable = "git",
    IReadOnlyDictionary<string, string>? environment = null)
{
    // Passed before the subcommand on every call. core.fsmonitor names a hook that Git runs on
    // commands reading the working tree (status, diff): repository configuration must not start it.
    private static readonly string[] _globalOptions = ["-c", "core.fsmonitor=false"];

    // Passed right after the subcommand for the commands that can print a patch. They disable the
    // external diff drivers (diff.external, diff.<driver>.command) and the textconv filters
    // (diff.<driver>.textconv), both commands taken from the repository configuration.
    private static readonly string[] _patchOptions = ["--no-ext-diff", "--no-textconv"];
    private static readonly HashSet<string> _patchSubcommands = ["diff", "show", "log"];

    public string WorkingDirectory { get; } = workingDirectory;

    // Runs `git <subcommand> <arguments>` and returns its standard output, decoded as UTF-8.
    public string Run(string subcommand, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(gitExecutable)
        {
            WorkingDirectory = WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        // ArgumentList, not Arguments: each argument reaches Git as is, without any quoting to get wrong.
        foreach (var argument in BuildArguments(subcommand, arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }
        // Git never waits for credentials typed in a terminal that nobody watches.
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        using var process = StartProcess(startInfo);
        // Both streams are read concurrently: a full stderr pipe would otherwise block Git forever.
        var standardError = process.StandardError.ReadToEndAsync();
        var standardOutput = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            var command = string.Join(' ', ["git", subcommand, .. arguments]);
            throw new GitCommandException(command, process.ExitCode, standardError.Result);
        }
        return standardOutput;
    }

    // For commands called with -z: returns the NUL-separated records, without the final terminator.
    public IReadOnlyList<string> RunNullSeparated(string subcommand, params string[] arguments)
    {
        var output = Run(subcommand, arguments);
        if (output.Length == 0)
        {
            return [];
        }
        return output.TrimEnd('\0').Split('\0');
    }

    private static IEnumerable<string> BuildArguments(string subcommand, string[] arguments) =>
        _patchSubcommands.Contains(subcommand)
            ? [.. _globalOptions, subcommand, .. _patchOptions, .. arguments]
            : [.. _globalOptions, subcommand, .. arguments];

    private Process StartProcess(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new GitNotFoundException(gitExecutable, innerException: null);
        }
        catch (Win32Exception exception)
        {
            throw new GitNotFoundException(gitExecutable, exception);
        }
    }
}

internal sealed class GitCommandException(string command, int exitCode, string standardError)
    : Exception($"`{command}` failed with exit code {exitCode}: {standardError.Trim()}")
{
    public string Command { get; } = command;
    public int ExitCode { get; } = exitCode;
    public string StandardError { get; } = standardError;
}

internal sealed class GitNotFoundException(string gitExecutable, Exception? innerException)
    : Exception(
        $"Git could not be started (`{gitExecutable}`): install Git and make sure it is on the PATH.",
        innerException);
