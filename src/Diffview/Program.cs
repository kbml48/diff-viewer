using System.CommandLine;
using System.Globalization;
using System.Reflection;
using Diffview.Analyses;
using Diffview.Git;
using Diffview.Model;
using Diffview.Report;

namespace Diffview;

internal static class Program
{
    private static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    // Takes the output streams as parameters so tests can run the CLI in-process.
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        var parseResult = BuildRootCommand().Parse(args);

        if (parseResult.Errors.Count > 0)
        {
            // The default parse error action prints the errors, then the help on the standard output:
            // both go to stderr here, so that the standard output stays clean for scripts.
            parseResult.Invoke(new InvocationConfiguration { Output = error, Error = error });
            return ExitCodes.UsageError;
        }

        // The default exception handler returns 1, which would read as a failed `check`:
        // an unexpected failure is an environment error instead.
        try
        {
            return parseResult.Invoke(
                new InvocationConfiguration { Output = output, Error = error, EnableDefaultExceptionHandler = false });
        }
#pragma warning disable CA1031 // Last-resort handler: any exception must map to the documented exit code.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            error.WriteLine($"error: {exception.Message}");
            return ExitCodes.UsageError;
        }
    }

    private static RootCommand BuildRootCommand()
    {
        var root = new RootCommand(
            "Review the changes of a branch before opening a pull request. "
            + "A subcommand name is always read as the command, never as a branch: "
            + "`diffview check` runs `check`. To review a branch with such a name, "
            + "put it after `--`: `diffview -- check`.");

        var port = new Option<int?>("--port")
        {
            Description = "Port of the local server, on 127.0.0.1.",
            HelpName = "n",
            DefaultValueFactory = _ => ServeCommand.DefaultPort,
            // A custom parser rather than a validator: a validator reading the value of a non-numeric
            // token throws instead of reporting a parse error.
            CustomParser = result =>
            {
                var token = result.Tokens.Count == 1 ? result.Tokens[0].Value : string.Empty;
                if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                    && value is >= 1 and <= 65535)
                {
                    return value;
                }

                result.AddError($"--port must be a number between 1 and 65535, not '{token}'.");
                return null;
            },
        };
        var noOpen = new Option<bool>("--no-open") { Description = "Do not open the view in the browser." };
        root.Options.Add(port);
        root.Options.Add(noOpen);
        var (rootBranch, rootBase) = AddRangeSymbols(root);
        SetVersionAction(root);
        root.SetAction(parseResult =>
        {
            var git = new GitRunner(Directory.GetCurrentDirectory());
            return ServeCommand.Run(
                git,
                Review.Load(git, parseResult.GetValue(rootBranch), parseResult.GetValue(rootBase)),
                Registry.All,
                parseResult.GetValue(port) ?? ServeCommand.DefaultPort,
                open: !parseResult.GetValue(noOpen),
                parseResult.InvocationConfiguration.Output,
                parseResult.InvocationConfiguration.Error);
        });

        var json = new Option<bool>("--json") { Description = "Print the summary as JSON." };
        var summary = new Command("summary", "Print a summary of the branch, without starting the server.") { json };
        var (summaryBranch, summaryBase) = AddRangeSymbols(summary);
        summary.SetAction(parseResult => SummaryCommand.Run(
            Review.Load(
                new GitRunner(Directory.GetCurrentDirectory()), parseResult.GetValue(summaryBranch), parseResult.GetValue(summaryBase)),
            Registry.All,
            parseResult.GetValue(json),
            parseResult.InvocationConfiguration.Output));

        var check = new Command("check", "Check that the branch is ready for review (exit code 1 if it is not).");
        var (checkBranch, checkBase) = AddRangeSymbols(check);
        check.SetAction(parseResult => CheckCommand.Run(
            Review.Load(
                new GitRunner(Directory.GetCurrentDirectory()), parseResult.GetValue(checkBranch), parseResult.GetValue(checkBase)),
            Registry.All,
            parseResult.InvocationConfiguration.Output));

        var template = new Option<bool>("--template") { Description = "Print a pre-filled execution report for the branch." };
        var schema = new Option<bool>("--schema") { Description = "Print the JSON Schema of the execution report." };
        var report = new Command("report", "Help write the execution report (exactly one of --template or --schema).")
        {
            template,
            schema,
        };
        var (reportBranch, reportBase) = AddRangeSymbols(report);
        report.Validators.Add(result =>
        {
            if (result.GetValue(template) == result.GetValue(schema))
            {
                result.AddError("report requires exactly one of --template or --schema.");
            }
            else if (result.GetValue(schema) && (result.GetValue(reportBranch) is not null || result.GetValue(reportBase) is not null))
            {
                // The schema does not depend on any branch: accepting one would hide a mistyped command.
                result.AddError("report --schema takes no branch and no --base.");
            }
        });
        report.SetAction(parseResult =>
        {
            if (parseResult.GetValue(template))
            {
                return ReportTemplateCommand.Run(
                    new GitRunner(Directory.GetCurrentDirectory()),
                    parseResult.GetValue(reportBranch),
                    parseResult.GetValue(reportBase),
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error);
            }

            // Printed byte for byte, so that the output can be saved and compared with the published schema.
            parseResult.InvocationConfiguration.Output.Write(ReportSchema.Read());
            return ExitCodes.Success;
        });

        var init = new Command("init", "Create the diffview configuration (.diffview.yml) and write the contract into AGENTS.md and CLAUDE.md.");
        init.SetAction(parseResult => InitCommand.Run(
            Directory.GetCurrentDirectory(),
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error));

        root.Subcommands.Add(summary);
        root.Subcommands.Add(check);
        root.Subcommands.Add(report);
        root.Subcommands.Add(init);
        return root;
    }

    // Every command that computes a range of commits accepts the branch to review and its base.
    private static (Argument<string?> Branch, Option<string?> Base) AddRangeSymbols(Command command)
    {
        var branch = new Argument<string?>("branch")
        {
            Description = "Branch to review (default: the current branch).",
            Arity = ArgumentArity.ZeroOrOne,
        };
        // Without this, an unknown option would be taken as the branch. Git refuses branch names
        // starting with '-', so such a value can only be a mistyped option.
        branch.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string?>() is { } value && value.StartsWith('-'))
            {
                result.AddError($"Unrecognized option '{value}'.");
            }
        });
        command.Arguments.Add(branch);
        var baseRef = new Option<string?>("--base")
        {
            Description = "Base to compare the branch with (default: detected automatically).",
            HelpName = "ref",
        };
        command.Options.Add(baseRef);
        return (branch, baseRef);
    }

    // Prints the same version as before System.CommandLine: the built-in action would print the
    // version of the entry assembly, which is the test host when the CLI runs in-process.
    private static void SetVersionAction(RootCommand root)
    {
        var version = root.Options.OfType<VersionOption>().Single();
        version.Action = new VersionAction();
    }

    private sealed class VersionAction : System.CommandLine.Invocation.SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine(Version);
            return ExitCodes.Success;
        }
    }

    // InformationalVersion is <Version> (Directory.Build.props, or the tag for release builds),
    // plus "+<commit sha>" when built from Git.
    internal static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";
}
