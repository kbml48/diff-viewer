using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Diffview.Output;

// The one set of JSON options of diffview (ARCHITECTURE.md, "Server / web boundary"): camelCase names,
// enums as camelCase strings, null values written so that the shape of every object stays the same.
// Relaxed escaping keeps "<=" and non-ASCII paths readable in `summary --json`; the JSON is never embedded in
// HTML: the web view parses it and renders repository content as text.
internal static class JsonOutput
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
