using Diffview.Git;
using Diffview.Model;

namespace Diffview.Output;

// Text output shared by `diffview check` and `diffview summary` (SPEC-V1.md, "Verdict et `diffview check`"): the
// range, every finding by severity in display order (the analysis order within a severity), then the verdict.
internal static class ResultsText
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
            var location = finding.Path is null ? "" : $"{OneLine(finding.Path)}: ";
            output.WriteLine($"{Label(finding.Severity)} [{id}] {location}{OneLine(finding.Message)}");
        }
        output.WriteLine(verdict == Verdict.Pass ? "Verdict: pass" : "Verdict: fail");
    }

    // One finding per line, even if a Git path or a message quoting the branch holds a line break, and no
    // terminal escape sequence: a path of the reviewed branch could otherwise move the cursor and erase lines.
    private static string OneLine(string text) =>
        string.Concat(text.ReplaceLineEndings(" ").Select(character => char.IsControl(character) ? ' ' : character));

    private static string Label(Severity severity) => severity switch
    {
        Severity.StrongWarning => "STRONG WARNING",
        Severity.Failure => "FAILURE",
        Severity.Warning => "WARNING",
        Severity.Info => "INFO",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, null),
    };
}
