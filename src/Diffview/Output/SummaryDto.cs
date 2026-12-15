using Diffview.Git;
using Diffview.Model;

namespace Diffview.Output;

// The JSON of `diffview summary --json` and of /api/summary (ARCHITECTURE.md, "Server / web boundary"),
// serialized with JsonOutput.Options. Renaming, adding or removing a property changes the contract of the web view.
// verdict: "pass" or "fail". files: every changed file, in Git's order. analyses: in registry order.
internal sealed record SummaryDto(RangeDto Range, Verdict Verdict, IReadOnlyList<FileDto> Files, IReadOnlyList<AnalysisDto> Analyses)
{
    public static SummaryDto From(Review review, IReadOnlyList<AnalysisResult> results) => new(
        RangeDto.From(review.Range),
        Verdicts.From(results),
        [.. review.Files.Select(FileDto.From)],
        [.. results.Select(AnalysisDto.From)]);
}

// The reviewed range, without GitCommonDir: a local path the web view has no use for.
// base: the name shown to the user (e.g. origin/main); every sha is a full commit sha.
internal sealed record RangeDto(string Branch, string BranchSha, string Base, string BaseSha, string MergeBase)
{
    public static RangeDto From(ReviewRange range) =>
        new(range.Branch, range.BranchSha, range.BaseName, range.BaseSha, range.MergeBase);
}

// oldPath: renames only, else null. additions and deletions are 0 for pure renames and binaries.
internal sealed record FileDto(string Path, string? OldPath, ChangeStatus Status, int Additions, int Deletions, bool IsBinary)
{
    public static FileDto From(ChangedFile file) =>
        new(file.Path, file.OldPath, file.Status, file.Additions, file.Deletions, file.IsBinary);
}

// findings: in the order the analysis reported them. details: the analysis-specific record, serialized by its
// runtime type (the property is an object), null when the analysis has none.
internal sealed record AnalysisDto(string Id, IReadOnlyList<FindingDto> Findings, object? Details)
{
    public static AnalysisDto From(AnalysisResult result) =>
        new(result.Id, [.. result.Findings.Select(finding => new FindingDto(finding.Severity, finding.Message, finding.Path))], result.Details);
}

// severity: "strongWarning", "failure", "warning" or "info". path: null when the finding is about no file.
internal sealed record FindingDto(Severity Severity, string Message, string? Path);
