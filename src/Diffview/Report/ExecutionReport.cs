using System.Text.Json;
using Diffview.Git;
using LateApexEarlySpeed.Json.Schema;

namespace Diffview.Report;

// The agent's declaration that every contract step passed on `Sha` (SPEC-V1.md, "Rapport d'exécution").
internal sealed record ExecutionReport(int Diffview, string Sha, string Base, string Agent, IReadOnlyList<ReportStep> Steps)
{
    // Relative to the Git common directory, so that every worktree of a clone reads the same reports.
    public static string RelativePath(string sha) => $"diffview/{sha}.json";
}

// Command, DurationMs, Log and Summary are informative: shown as is, never analysed. DurationMs is a decimal
// because the schema's "integer" also accepts 3.0 or 1e3, which a long cannot read.
internal sealed record ReportStep(string Name, string Status, string? Command, decimal? DurationMs, string? Log, string? Summary);

// Report is null if and only if Error is set; both are null when there is no report at all.
internal sealed record ReportReadResult(ExecutionReport? Report, string? Error);

internal static class ExecutionReportReader
{
    private const int MaxCitedError = 200;

    private static readonly Lazy<JsonValidator> _validator = new(() => new JsonValidator(ReportSchema.Read()));

    private static readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web);

    // The report of the tip of the range. Never throws for the file's content: a problem is an error message.
    public static ReportReadResult ReadForTip(IRepositoryReader repository, ReviewRange range)
    {
        var text = repository.ReadCommonDirFile(ExecutionReport.RelativePath(range.BranchSha));
        return text is null ? new(null, null) : Parse(text);
    }

    public static ReportReadResult Parse(string text)
    {
        try
        {
            // Duplicate keys are rejected: otherwise the schema and the deserializer could each read a different one.
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var validation = _validator.Value.Validate(document.RootElement);
            if (!validation.IsValid)
            {
                // The library's message may quote the whole invalid value (e.g. a long log): cut to keep one short line.
                var error = validation.ValidationErrors.FirstOrDefault();
                var cited = $"{error?.InstanceLocation} {error?.ErrorMessage}".Trim();
                return Invalid($"does not match the schema of `diffview report --schema`: {(cited.Length > MaxCitedError ? cited[..MaxCitedError] + "…" : cited)}");
            }
            return new(document.RootElement.Deserialize<ExecutionReport>(_serializerOptions)!, null);
        }
        catch (JsonException exception)
        {
            return Invalid($"is not valid JSON: {exception.Message}");
        }
    }

    private static ReportReadResult Invalid(string error) => new(null, error);
}
