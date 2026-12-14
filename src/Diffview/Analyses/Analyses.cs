using Diffview.Analyses.FlaggedFiles;
using Diffview.Model;

namespace Diffview.Analyses;

// The analysis registry (ARCHITECTURE.md, invariant 3): the only file that two analysis pull requests
// both touch. Add one line per analysis; commands run them in this order.
internal static class Registry
{
    public static IReadOnlyList<IAnalysis> All { get; } =
    [
        new FlaggedFilesAnalysis(),
        new Readability.ReadabilityAnalysis(),
    ];
}
