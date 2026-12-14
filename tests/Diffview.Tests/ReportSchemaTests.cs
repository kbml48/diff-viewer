using System.Text.Json;

namespace Diffview.Tests;

public class ReportSchemaTests
{
    private static (int ExitCode, string Output, string Error) RunReportSchema()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = Program.Run(["report", "--schema"], output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public void ReportSchemaPrintsTheSourceSchemaUnchangedAndSucceeds()
    {
        var (exitCode, output, error) = RunReportSchema();

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(error);
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.schema.json"));
        Assert.Equal(source, output);
    }

    [Fact]
    public void ReportSchemaIsAValidDraft202012JsonSchema()
    {
        var (_, output, _) = RunReportSchema();

        using var schema = JsonDocument.Parse(output);
        Assert.Equal(
            "https://json-schema.org/draft/2020-12/schema",
            schema.RootElement.GetProperty("$schema").GetString());
    }
}
