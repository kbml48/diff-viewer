using System.Text;
using Diffview.Git;

namespace Diffview;

// `diffview init` (SPEC-V1.md, "`diffview init`"): creates the repository configuration from
// templates/diffview.yml, writes the contract (templates/agents-contract.md) into AGENTS.md and
// points CLAUDE.md to AGENTS.md.
internal static class InitCommand
{
    public const string ConfigFileName = ".diffview.yml";

    // Logical name given to templates/diffview.yml in Diffview.csproj: the binary embeds the
    // repository file itself, so the template has a single source.
    private const string ConfigTemplateResource = "Diffview.Templates.diffview.yml";
    private const string ContractTemplateResource = "Diffview.Templates.agents-contract.md";

    // Strict: a file that is not UTF-8 is reported rather than rewritten with replacement characters.
    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static int Run(string workingDirectory, TextWriter output, TextWriter error)
    {
        string repositoryRoot;
        try
        {
            // The configuration lives at the root of the working tree, wherever init is run from.
            repositoryRoot = new GitRunner(workingDirectory).Run("rev-parse", "--show-toplevel").TrimEnd('\n');
        }
        catch (GitCommandException exception)
        {
            // Also raised for a bare repository or inside .git: there is no working tree to configure.
            // Git's own message follows, for the other causes (unsafe ownership, corrupt repository…).
            error.WriteLine("error: diffview init must be run inside the working tree of a Git repository.");
            if (!string.IsNullOrWhiteSpace(exception.StandardError))
            {
                error.WriteLine(exception.StandardError.TrimEnd());
            }
            return ExitCodes.UsageError;
        }

        // Computed before writing anything: a marker error leaves every file unchanged.
        var agents = new TextFile(Path.Combine(repositoryRoot, "AGENTS.md"));
        var claude = new TextFile(Path.Combine(repositoryRoot, "CLAUDE.md"));
        string newAgents, newClaude;
        try
        {
            newAgents = AgentFiles.WriteContract(agents.Read(), ReadContractTemplate());
            newClaude = AgentFiles.WriteClaudeReference(claude.Read());
        }
        catch (AgentFileException exception)
        {
            error.WriteLine($"error: {exception.Message}; no file was changed.");
            return ExitCodes.UsageError;
        }

        CreateConfig(repositoryRoot, output);
        output.WriteLine(agents.Write(newAgents)
            ? "Wrote the diffview contract in AGENTS.md."
            : "AGENTS.md already contains the current contract: left unchanged.");
        output.WriteLine(claude.Write(newClaude)
            ? $"Added `{AgentFiles.ClaudeReference}` to CLAUDE.md."
            : "CLAUDE.md already refers to AGENTS.md: left unchanged.");
        return ExitCodes.Success;
    }

    private static void CreateConfig(string repositoryRoot, TextWriter output)
    {
        var configPath = Path.Combine(repositoryRoot, ConfigFileName);
        if (File.Exists(configPath))
        {
            // The human may already have replaced the TODOs: never overwrite their configuration.
            output.WriteLine($"{ConfigFileName} already exists: left unchanged.");
            return;
        }

        using (var template = OpenTemplate(ConfigTemplateResource))
        {
            WriteNewFile(configPath, template);
        }
        output.WriteLine($"Created {ConfigFileName}: replace every TODO with the command of the step, or `skip` with a reason.");
    }

    // Creates the file with the content, or leaves no file: a truncated one would be "left unchanged"
    // by every later init. CreateNew fails rather than overwrite a file that appeared after the check
    // of the caller, and such a file is never deleted.
    internal static void WriteNewFile(string path, Stream content)
    {
        var created = false;
        try
        {
            // Disposed inside the try: the buffered bytes are only written to disk (and can only
            // fail, e.g. disk full) when the stream is flushed by Dispose.
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            created = true;
            content.CopyTo(file);
        }
        catch (Exception) when (created)
        {
            File.Delete(path);
            throw;
        }
    }

    private static Stream OpenTemplate(string resource) =>
        typeof(InitCommand).Assembly.GetManifestResourceStream(resource)
        ?? throw new InvalidOperationException($"Embedded resource '{resource}' not found.");

    private static string ReadContractTemplate()
    {
        using var reader = new StreamReader(OpenTemplate(ContractTemplateResource), _utf8);
        return reader.ReadToEnd();
    }

    // A UTF-8 text file rewritten byte for byte: its byte order mark, if any, is kept.
    private sealed class TextFile(string path)
    {
        private bool _hasByteOrderMark;
        private string? _content;

        // Null when the file does not exist.
        public string? Read()
        {
            if (!File.Exists(path))
            {
                return null;
            }
            var bytes = File.ReadAllBytes(path);
            var preamble = _utf8.Preamble;
            _hasByteOrderMark = bytes.AsSpan().StartsWith(preamble);
            try
            {
                _content = _utf8.GetString(bytes.AsSpan(_hasByteOrderMark ? preamble.Length : 0));
            }
            catch (DecoderFallbackException)
            {
                throw new AgentFileException($"{Path.GetFileName(path)} is not valid UTF-8");
            }
            return _content;
        }

        // Writes only a changed content, so that a second init does not touch the file at all.
        public bool Write(string content)
        {
            if (content == _content)
            {
                return false;
            }
            var bytes = _utf8.GetBytes(content);
            File.WriteAllBytes(path, _hasByteOrderMark ? [.. _utf8.Preamble, .. bytes] : bytes);
            return true;
        }
    }
}
