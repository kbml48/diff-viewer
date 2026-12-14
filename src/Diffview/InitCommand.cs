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
            error.WriteLine(exception.StandardError.TrimEnd());
            return ExitCodes.UsageError;
        }

        var configPath = Path.Combine(repositoryRoot, ConfigFileName);
        if (File.Exists(configPath))
        {
            // The human may already have replaced the TODOs: never overwrite their configuration.
            output.WriteLine($"{ConfigFileName} already exists: left unchanged.");
            return ExitCodes.Success;
        }

        using var template = OpenConfigTemplate();
        // CreateNew: if the file appears after the check above, fail rather than overwrite it.
        using (var file = new FileStream(configPath, FileMode.CreateNew, FileAccess.Write))
        {
            try
            {
                template.CopyTo(file);
            }
            catch (IOException)
            {
                // A truncated file would be "left unchanged" by every later init: remove it.
                file.Dispose();
                File.Delete(configPath);
                throw;
            }
        }
        output.WriteLine($"Created {ConfigFileName}: replace every TODO with the command of the step, or `skip` with a reason.");
        return ExitCodes.Success;
    }

    private static Stream OpenConfigTemplate() =>
        typeof(InitCommand).Assembly.GetManifestResourceStream(ConfigTemplateResource)
        ?? throw new InvalidOperationException($"Embedded resource '{ConfigTemplateResource}' not found.");
}
