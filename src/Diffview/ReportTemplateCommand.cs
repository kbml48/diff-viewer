using Diffview.Configuration;
using Diffview.Git;
using Diffview.Report;

namespace Diffview;

// `diffview report --template`: prints the skeleton of the execution report on stdout, so that it can be redirected
// to a file as is, and where to save it on stderr. Errors resolving the range propagate: Program.Run reports them
// with exit code 2.
internal static class ReportTemplateCommand
{
    public static int Run(GitRunner git, string? branch, string? baseRef, TextWriter output, TextWriter error)
    {
        var range = ReviewRange.Resolve(git, branch, baseRef);
        var read = DiffviewConfigReader.ReadAtBase(new GitRepositoryReader(git, range.GitCommonDir), range);
        if (read.Config is null)
        {
            // Unlike `check`, no skeleton can be built without knowing the required steps: every problem is
            // listed so that they are fixed at once.
            foreach (var problem in read.Errors)
            {
                error.WriteLine($"error: {DiffviewConfig.FileName}: {problem}");
            }
            return ExitCodes.UsageError;
        }

        ReportTemplate.Write(range, read.Config, output);
        error.WriteLine($"Save the completed report as {ReportTemplate.PathFor(range)}");
        return ExitCodes.Success;
    }
}
