namespace Diffview.Report;

// JSON Schema of the execution report (SPEC-V1.md, "Rapport d'exécution"), embedded in the binary.
internal static class ReportSchema
{
    internal const string ResourceName = "Diffview.Report.report.schema.json";

    // Read on each call: only `report --schema` and `check` need it, once per process.
    internal static string Read()
    {
        using var stream = typeof(ReportSchema).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
