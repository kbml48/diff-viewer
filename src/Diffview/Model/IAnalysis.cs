namespace Diffview.Model;

// One check of the review (ARCHITECTURE.md, "Shared model"). It reads only the Review, never another analysis,
// and reports problems of the branch as findings: an exception means a bug of diffview (exit code 2).
internal interface IAnalysis
{
    // Stable kebab-case identifier (e.g. "volume"), written in the JSON output.
    string Id { get; }

    AnalysisResult Run(Review review);
}

// Details: an analysis-specific record serialized as is in the JSON output, null when it has none.
internal sealed record AnalysisResult(string Id, IReadOnlyList<Finding> Findings, object? Details = null);

// Message: one line, for humans. Path: the Git path ('/' separators) the finding is about, if any.
internal sealed record Finding(Severity Severity, string Message, string? Path = null);

// Declared in display order: control files first, then what fails `check`, then the rest.
internal enum Severity
{
    StrongWarning,
    Failure,
    Warning,
    Info,
}
