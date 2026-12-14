namespace Diffview.Model;

internal enum Verdict
{
    Pass,
    Fail,
}

internal static class Verdicts
{
    // Only a Failure fails the review: warnings, even strong ones, are for the human to weigh.
    public static Verdict From(IEnumerable<AnalysisResult> results) =>
        results.SelectMany(result => result.Findings).Any(finding => finding.Severity == Severity.Failure)
            ? Verdict.Fail
            : Verdict.Pass;
}
