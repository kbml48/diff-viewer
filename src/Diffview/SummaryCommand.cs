using System.Text.Json;
using Diffview.Model;
using Diffview.Output;

namespace Diffview;

// `diffview summary` (SPEC-V1.md, "Interface CLI"): the same analyses and text as `check`, or the SummaryDto
// as JSON. It informs and does not gate: exit code 0 whatever the verdict. Errors building the review
// propagate: Program.Run reports them with exit code 2.
internal static class SummaryCommand
{
    public static int Run(Review review, IReadOnlyList<IAnalysis> analyses, bool json, TextWriter output)
    {
        var results = AnalysisRunner.RunAll(review, analyses);
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(SummaryDto.From(review, results), JsonOutput.Options));
        }
        else
        {
            ResultsText.Write(output, review.Range, results, Verdicts.From(results));
        }
        return ExitCodes.Success;
    }
}
