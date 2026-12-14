namespace Diffview.Model;

internal static class AnalysisRunner
{
    // Runs the analyses in order. A result under another id than its analysis's would be shown and
    // serialized under the wrong name: it is a diffview bug, reported as an exception (exit code 2).
    public static IReadOnlyList<AnalysisResult> RunAll(Review review, IEnumerable<IAnalysis> analyses)
    {
        var results = new List<AnalysisResult>();
        foreach (var analysis in analyses)
        {
            var result = analysis.Run(review);
            if (result.Id != analysis.Id)
            {
                throw new InvalidOperationException(
                    $"The analysis '{analysis.Id}' returned a result with the id '{result.Id}'.");
            }
            results.Add(result);
        }
        return results;
    }
}
