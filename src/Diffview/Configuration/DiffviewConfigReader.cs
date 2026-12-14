using Diffview.Git;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Diffview.Configuration;

// Reads and validates .diffview.yml (format: templates/diffview.yml). Never throws for the file's content: every
// problem is an error message, and all of them are reported at once.
internal static class DiffviewConfigReader
{
    private const string Todo = "TODO";
    private const string Skip = "skip";

    // Always at the base sha: the branch under review must not change the rules that review it.
    public static ConfigReadResult ReadAtBase(IRepositoryReader repository, ReviewRange range)
    {
        var text = repository.ReadFileAt(range.BaseSha, DiffviewConfig.FileName);
        return text is null
            ? Invalid($"missing on the base '{range.BaseName}': run `diffview init` and merge it")
            : Parse(text);
    }

    public static ConfigReadResult Parse(string text)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException exception)
        {
            // The message of YamlDotNet already starts with the position ("(Line: 2, Col: 3, ...): ...").
            return Invalid($"invalid YAML {exception.Message}");
        }
        if (stream.Documents.Count != 1 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            return Invalid("must be one YAML mapping with 'version' and 'steps'");
        }

        var errors = Duplicates(root).ToList();
        foreach (var key in Keys(root).Except(["version", "steps"]))
        {
            errors.Add($"unknown key '{key}'");
        }
        if (Value(root, "version") is not YamlScalarNode { Value: "1" })
        {
            errors.Add("'version' must be 1");
        }
        var steps = new List<StepConfig>();
        if (Value(root, "steps") is YamlMappingNode stepsNode)
        {
            ReadSteps(stepsNode, steps, errors);
        }
        else
        {
            errors.Add($"'steps' must map each of {string.Join(", ", DiffviewConfig.ConfigurableSteps)} to a command or to `skip: <reason>`");
        }
        return errors.Count > 0 ? new(null, errors) : new(new DiffviewConfig(1, steps), []);
    }

    private static void ReadSteps(YamlMappingNode stepsNode, List<StepConfig> steps, List<string> errors)
    {
        errors.AddRange(Duplicates(stepsNode));
        foreach (var name in Keys(stepsNode).Except(DiffviewConfig.ConfigurableSteps))
        {
            errors.Add(name == DiffviewConfig.CodeReview
                ? $"step '{name}' cannot be configured: it is always required"
                : $"unknown step '{name}'");
        }
        foreach (var name in DiffviewConfig.ConfigurableSteps)
        {
            switch (Value(stepsNode, name))
            {
                case null:
                    errors.Add($"step '{name}' is missing");
                    break;
                case YamlScalarNode todo when Is(todo, Todo):
                    errors.Add($"step '{name}' is not configured");
                    break;
                // `build: skip` would otherwise run a command named skip.
                case YamlScalarNode skip when Is(skip, Skip):
                case YamlMappingNode skipNode when skipNode.Children.Count == 1 && Value(skipNode, Skip) is YamlScalarNode reason && Text(reason) is null:
                    errors.Add($"step '{name}' is skipped without a reason: write `skip: <reason>`");
                    break;
                case YamlMappingNode skipNode when skipNode.Children.Count == 1 && Value(skipNode, Skip) is YamlScalarNode reason:
                    steps.Add(new StepConfig(name, null, Text(reason)));
                    break;
                case YamlScalarNode command when Text(command) is not null:
                    steps.Add(new StepConfig(name, Text(command), null));
                    break;
                default:
                    errors.Add($"step '{name}' must be a command or `skip: <reason>`");
                    break;
            }
        }
    }

    // A key that is not a scalar (`? [a, b]`) is shown as YAML, so it is reported as unknown. Keys are compared as
    // text, whatever their quoting or tag, so that a key is either read or reported as unknown.
    private static IEnumerable<string> Keys(YamlMappingNode node) => node.Children.Keys.Select(key => key.ToString());

    // YamlDotNet only rejects keys equal in tag and text: `build: make` then `!!str build: TODO` would load, and
    // Value would silently read the first one.
    private static IEnumerable<string> Duplicates(YamlMappingNode node) =>
        Keys(node).GroupBy(key => key).Where(group => group.Count() > 1).Select(group => $"duplicate key '{group.Key}'");

    private static YamlNode? Value(YamlMappingNode node, string key) =>
        node.Children.FirstOrDefault(pair => pair.Key.ToString() == key).Value;

    // The trimmed text of a scalar; null when it is empty or a plain YAML null (`~`, `null`), which must not read
    // as a command or a reason named "null".
    private static string? Text(YamlScalarNode node) =>
        string.IsNullOrWhiteSpace(node.Value)
        || node.Style == ScalarStyle.Plain && node.Value is "~" or "null" or "Null" or "NULL"
            ? null
            : node.Value.Trim();

    // TODO and skip in any case: `build: todo` must not run a command named todo.
    private static bool Is(YamlScalarNode node, string keyword) =>
        string.Equals(Text(node), keyword, StringComparison.OrdinalIgnoreCase);

    private static ConfigReadResult Invalid(string error) => new(null, [error]);
}
