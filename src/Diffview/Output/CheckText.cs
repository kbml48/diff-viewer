using Diffview.Git;
using Diffview.Model;

namespace Diffview.Output;

// Text output of `diffview check` (SPEC-V1.md, "Verdict et `diffview check`"): the range, every finding by
// severity in display order (the analysis order within a severity), then the verdict.
internal static class CheckText
{
    public static void Write(TextWriter output, ReviewRange range, IReadOnlyList<AnalysisResult> results, Verdict verdict)
    {
        output.WriteLine($"Reviewing {range.Branch} against {range.BaseName}.");
        // OrderBy is stable: findings of the same severity keep the order of the registry.
        var findings = results
            .SelectMany(result => result.Findings.Select(finding => (result.Id, Finding: finding)))
            .OrderBy(item => item.Finding.Severity);
        foreach (var (id, finding) in findings)
        {
            var location = finding.Path is null ? "" : $"{finding.Path}: ";
            output.WriteLine($"{Label(finding.Severity)} [{id}] {location}{finding.Message}");
        }
        output.WriteLine(verdict == Verdict.Pass ? "Verdict: pass" : "Verdict: fail");
    }

    private static string Label(Severity severity) => severity switch
    {
        Severity.StrongWarning => "STRONG WARNING",
        Severity.Failure => "FAILURE",
        Severity.Warning => "WARNING",
        Severity.Info => "INFO",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, null),
    };
}
