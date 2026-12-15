using Diffview.Model;

namespace Diffview.Analyses;

// The analysis registry (ARCHITECTURE.md, invariant 3): the only file that two analysis pull requests
// both touch. Add one line per analysis; commands run them in this order.
internal static class Registry
{
    public static IReadOnlyList<IAnalysis> All { get; } =
    [
        new FlaggedFiles.FlaggedFilesAnalysis(),
        new FlaggedFilesCited.FlaggedFilesCitedAnalysis(),
        new Readability.ReadabilityAnalysis(),
        new Volume.VolumeAnalysis(),
        new Split.SplitAnalysis(),
        new Config.ConfigAnalysis(),
        new Contract.ContractAnalysis(),
    ];
}
