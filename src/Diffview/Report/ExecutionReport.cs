using System.Text.Json;
using Diffview.Git;
using LateApexEarlySpeed.Json.Schema;

namespace Diffview.Report;

// The agent's declaration that every contract step passed on `Sha` (SPEC-V1.md, "Rapport d'exécution").
internal sealed record ExecutionReport(decimal Diffview, string Sha, string Base, string Agent, IReadOnlyList<ReportStep> Steps)
{
    // Relative to the Git common directory, so that every worktree of a clone reads the same reports.
    public static string RelativePath(string sha) => $"diffview/{sha}.json";
}

// Command, DurationMs, Log and Summary are informative: shown as is, never analysed. Numbers are decimals, here and
// for ExecutionReport.Diffview, because the schema compares numbers by value: it accepts 1.0 or 3.0, which an int
// or a long cannot read.
internal sealed record ReportStep(string Name, string Status, string? Command, decimal? DurationMs, string? Log, string? Summary);

// Both are null when there is no report; Error is set when the file exists but is invalid; Report is set when it is valid.
internal sealed record ReportReadResult(ExecutionReport? Report, string? Error);

internal static class ExecutionReportReader
{
    private const int MaxCitedError = 200;

    private static readonly Lazy<JsonValidator> _validator = new(() => new JsonValidator(ReportSchema.Read()));

    // Case-sensitive and without number handling: the schema alone decides what is valid.
    private static readonly JsonSerializerOptions _serializerOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // The report of the tip of the range. Never throws for the file's content: a problem is an error message.
    public static ReportReadResult ReadForTip(IRepositoryReader repository, ReviewRange range)
    {
        var text = repository.ReadCommonDirFile(ExecutionReport.RelativePath(range.BranchSha));
        return text is null ? new(null, null) : Parse(text);
    }

    public static ReportReadResult Parse(string text)
    {
        JsonDocument document;
        try
        {
            // Duplicate keys are rejected: otherwise the schema and the deserializer could each read a different one.
            document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            return Invalid($"is not valid JSON: {exception.Message}");
        }
        using (document)
        {
            var validation = _validator.Value.Validate(document.RootElement);
            if (!validation.IsValid)
            {
                // The library's message may quote the whole invalid value (e.g. a long log): cut to keep one short line.
                var error = validation.ValidationErrors.FirstOrDefault();
                return Invalid($"does not match the schema of `diffview report --schema`: {Cut($"{error?.InstanceLocation} {error?.ErrorMessage}".Trim())}");
            }
            try
            {
                return new(document.RootElement.Deserialize<ExecutionReport>(_serializerOptions)!, null);
            }
            catch (JsonException exception)
            {
                // Defensive: the validator rejects integers beyond 64 bits today, but a schema-valid value out of reach of
                // the record must not read as invalid JSON or escape as an exception.
                return Invalid($"holds a value diffview cannot read: {Cut(exception.Message)}");
            }
        }
    }

    private static string Cut(string message) => message.Length > MaxCitedError ? message[..MaxCitedError] + "…" : message;

    private static ReportReadResult Invalid(string error) => new(null, error);
}
