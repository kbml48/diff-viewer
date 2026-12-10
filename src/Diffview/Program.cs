using System.Reflection;

namespace Diffview;

internal static class Program
{
    private static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    // Takes the output streams as parameters so tests can run the CLI in-process.
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is ["--version"])
        {
            output.WriteLine(Version);
            return 0;
        }

        error.WriteLine("Usage: diffview --version");
        return 2;
    }

    // InformationalVersion is <Version> from Directory.Build.props, plus "+<commit sha>" when built from Git.
    internal static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";
}
