using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Diffview.Git;

// The only way diffview calls Git (SPEC-V1.md, "Accès Git"): the `git` binary in a subprocess,
// never through a shell. Production code only runs read-only commands (the test fixture also writes).
// diffview must never run code from the reviewed repository, so every call carries the options below.
// Not covered: clean/smudge filters, which Git can run when it reads working tree files (#103).
internal sealed class GitRunner(
    string workingDirectory,
    string gitExecutable = "git",
    IReadOnlyDictionary<string, string>? environment = null)
{
    // Passed before the subcommand on every call, each disabling a program named by the repository
    // configuration: core.fsmonitor is a hook run by commands reading the working tree (status, diff);
    // log.showSignature makes log and show start gpg.program to verify signed commits.
    private static readonly string[] _globalOptions =
        ["-c", "core.fsmonitor=false", "-c", "log.showSignature=false"];

    // Passed right after the subcommand for the commands that can print a patch. They disable the
    // external diff drivers (diff.external, diff.<driver>.command) and the textconv filters
    // (diff.<driver>.textconv), both commands taken from the repository configuration.
    // The list is closed: a caller using another subcommand that runs them (blame, format-patch,
    // range-diff) must add it here first.
    private static readonly string[] _patchOptions = ["--no-ext-diff", "--no-textconv"];
    private static readonly HashSet<string> _patchSubcommands = ["diff", "show", "log"];

    // Variables that would make Git use another repository, index or configuration than the working
    // directory's, inherited for example when diffview runs from a Git hook.
    private static readonly string[] _locationVariables =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY",
        "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE", "GIT_CONFIG", "GIT_CONFIG_PARAMETERS",
        "GIT_CONFIG_COUNT",
    ];

    public string WorkingDirectory { get; } = workingDirectory;

    // Runs `git <subcommand> <arguments>` and returns its standard output, decoded as UTF-8.
    public string Run(string subcommand, params string[] arguments) => Execute(input: null, subcommand, arguments);

    // Same as Run, with `input` written to the standard input of Git (encoded as UTF-8), for the
    // batch commands that read their requests there (cat-file --batch-check).
    public string RunWithInput(string input, string subcommand, params string[] arguments) =>
        Execute(input, subcommand, arguments);

    private string Execute(string? input, string subcommand, string[] arguments)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var startInfo = new ProcessStartInfo(gitExecutable)
        {
            WorkingDirectory = WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = input is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = input is null ? null : utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        // ArgumentList, not Arguments: each argument reaches Git as is, without any quoting to get wrong.
        foreach (var argument in BuildArguments(subcommand, arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }
        foreach (var name in _locationVariables)
        {
            startInfo.Environment.Remove(name);
        }
        // Git never waits for credentials typed in a terminal that nobody watches.
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        using var process = StartProcess(startInfo);
        // The streams are read concurrently with the input being written: a full stdout or stderr pipe
        // would otherwise block Git, and so this write, forever.
        var standardError = process.StandardError.ReadToEndAsync();
        var standardOutputTask = process.StandardOutput.ReadToEndAsync();
        if (input is not null)
        {
            try
            {
                process.StandardInput.Write(input);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // Git exited before reading all its input (broken pipe): its exit code and stderr,
                // checked below, tell why.
            }
        }
        // GetResult, not Result: a read failure keeps its own message instead of an AggregateException.
        var standardOutput = standardOutputTask.GetAwaiter().GetResult();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            var command = string.Join(' ', ["git", subcommand, .. arguments]);
            throw new GitCommandException(command, process.ExitCode, standardError.GetAwaiter().GetResult());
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
        // Only the final terminator is removed: an empty last record stays a record.
        return (output.EndsWith('\0') ? output[..^1] : output).Split('\0');
    }

    private static IEnumerable<string> BuildArguments(string subcommand, string[] arguments) =>
        _patchSubcommands.Contains(subcommand)
            ? [.. _globalOptions, subcommand, .. _patchOptions, .. arguments]
            : [.. _globalOptions, subcommand, .. arguments];

    private Process StartProcess(ProcessStartInfo startInfo)
    {
        // Process.Start reports a missing working directory like a missing executable.
        if (!Directory.Exists(WorkingDirectory))
        {
            throw new DirectoryNotFoundException($"Git working directory not found: {WorkingDirectory}");
        }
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
