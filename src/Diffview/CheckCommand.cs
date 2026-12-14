using Diffview.Model;
using Diffview.Output;

namespace Diffview;

// `diffview check` (SPEC-V1.md, "Verdict et `diffview check`"): runs every analysis on the review and fails when the
// verdict does. Errors building the review propagate: Program.Run reports them with exit code 2.
internal static class CheckCommand
{
    public static int Run(Review review, IReadOnlyList<IAnalysis> analyses, TextWriter output)
    {
        var results = analyses.Select(analysis => analysis.Run(review)).ToList();
        var verdict = Verdicts.From(results);
        CheckText.Write(output, review.Range, results, verdict);
        return verdict == Verdict.Pass ? ExitCodes.Success : ExitCodes.CheckFailed;
    }
}
