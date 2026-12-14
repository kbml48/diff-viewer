using Diffview.Git;

namespace Diffview;

// `diffview init` (SPEC-V1.md, "`diffview init`"): creates the repository configuration from
// templates/diffview.yml. Writing the contract into AGENTS.md / CLAUDE.md is not done here yet.
internal static class InitCommand
{
    public const string ConfigFileName = ".diffview.yml";

    // Logical name given to templates/diffview.yml in Diffview.csproj: the binary embeds the
    // repository file itself, so the template has a single source.
    private const string ConfigTemplateResource = "Diffview.Templates.diffview.yml";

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

        var configPath = Path.Combine(repositoryRoot, ConfigFileName);
        if (File.Exists(configPath))
        {
            // The human may already have replaced the TODOs: never overwrite their configuration.
            output.WriteLine($"{ConfigFileName} already exists: left unchanged.");
            return ExitCodes.Success;
        }

        using (var template = OpenConfigTemplate())
        {
            WriteNewFile(configPath, template);
        }
        output.WriteLine($"Created {ConfigFileName}: replace every TODO with the command of the step, or `skip` with a reason.");
        return ExitCodes.Success;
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

    private static Stream OpenConfigTemplate() =>
        typeof(InitCommand).Assembly.GetManifestResourceStream(ConfigTemplateResource)
        ?? throw new InvalidOperationException($"Embedded resource '{ConfigTemplateResource}' not found.");
}
