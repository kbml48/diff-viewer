using System.Text.Json;
using Diffview.Configuration;
using Diffview.Git;

namespace Diffview.Report;

// The skeleton printed by `report --template` (SPEC-V1.md, "Comment diffview fait connaître le contrat"): what
// diffview knows is filled in, what only the agent knows is left as "TODO". "TODO" is never a valid status
// (report.schema.json requires "ok"), so a skeleton saved without being completed fails `check`.
internal static class ReportTemplate
{
    public const string ToComplete = "TODO";

    // Where the execution report of the reviewed tip is read from (SPEC-V1.md, "Rapport d'exécution").
    public static string PathFor(ReviewRange range) =>
        Path.Combine(range.GitCommonDir, "diffview", $"{range.BranchSha}.json");

    // The whole skeleton; its steps are the required steps of the base configuration, in the contract order,
    // code-review last.
    public static void Write(ReviewRange range, DiffviewConfig config, TextWriter output)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("diffview", 1);
            json.WriteString("sha", range.BranchSha);
            json.WriteString("base", range.BaseName);
            json.WriteString("agent", ToComplete);
            json.WriteStartArray("steps");
            foreach (var step in config.RequiredSteps)
            {
                json.WriteStartObject();
                json.WriteString("name", step);
                json.WriteString("status", ToComplete);
                if (step == DiffviewConfig.CodeReview)
                {
                    json.WriteString("summary", ToComplete);
                }
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        output.WriteLine(System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
    }
}
