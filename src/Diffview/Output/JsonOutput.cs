using System.Text.Json;
using System.Text.Json.Serialization;

namespace Diffview.Output;

// The one set of JSON options of diffview (ARCHITECTURE.md, "Server / web boundary"): camelCase names,
// enums as camelCase strings, null values written so that the shape of every object stays the same.
internal static class JsonOutput
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };
}
