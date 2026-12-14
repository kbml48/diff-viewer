using Diffview.Model;

namespace Diffview.Analyses.FlaggedFiles;

// Draws the human's attention to control files (strong warning) and critical points (warning) among the changed
// files (SPEC-V1.md, "Fichiers à signaler"): one finding per flagged file. Never fails `check`.
internal sealed class FlaggedFilesAnalysis : IAnalysis
{
    public string Id => "flagged-files";

    public AnalysisResult Run(Review review)
    {
        var findings = new List<Finding>();
        foreach (var file in review.Files)
        {
            if (FileFlags.Classify(file) is not { } flag)
            {
                continue;
            }
            var (severity, label) = flag.Kind == FlagKind.Control
                ? (Severity.StrongWarning, "Control file")
                : (Severity.Warning, "Critical point");
            var renamed = file.OldPath is null ? "" : $", renamed from {file.OldPath}";
            findings.Add(new Finding(severity, $"{label} ({flag.Category}){renamed}.", file.Path));
        }
        return new AnalysisResult(Id, findings);
    }
}
