using System.Diagnostics;
using System.Text;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/design-ready with node on issue bodies written to its stdin.
public sealed class DesignReadyScriptTests
{
    private const string Files = "## Fichiers\n\n- `scripts/a` : nouveau.\n";
    private const string Invariants = "## Invariants\n\n- INV-1 : un énoncé — test : `ATests.Holds`\n";
    private const string CriticalZones = "## Zones critiques\n\n- `scripts/a`, la boucle.\n";

    [Fact]
    public void AcceptsACompleteDesign()
    {
        // As GitHub stores it: CRLF line endings, template comments left, other sections around it.
        var body = ("## Objectif\n\nx\n\n" + Files + "<!-- Un commentaire. -->\n" + Invariants
            + "- INV-2 : un autre — test : `ATests.AlsoHolds` (à créer)\n" + CriticalZones + "## Dépendances\n\nAucune.\n")
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        var (exitCode, output) = RunDesignReady(body);

        Assert.Equal(0, exitCode);
        Assert.Empty(output);
    }

    [Fact]
    public void RejectsAMissingSection()
    {
        // A level-3 title is not the section, and a section missing alone is named alone.
        var (exitCode, output) = RunDesignReady(Files + "### Invariants\n\n- INV-1 : x — test : `T`\n" + CriticalZones);

        Assert.Equal(1, exitCode);
        Assert.Equal("missing section: ## Invariants\n", output);
    }

    [Fact]
    public void RejectsAnEmptySection()
    {
        // The sections of the issue template, still unfilled: a comment and an empty list item each.
        var (exitCode, output) = RunDesignReady(
            "## Fichiers\n\n<!-- Chaque fichier\net son rôle. -->\n\n- \n\n## Invariants\n\n## Zones critiques\n\n- [ ]\n");

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "empty section: ## Fichiers\nempty section: ## Invariants\nempty section: ## Zones critiques\n",
            output);
    }

    [Fact]
    public void RejectsAnInvariantWithoutTest()
    {
        var (exitCode, output) = RunDesignReady(
            Files + Invariants + "- INV-2 : un énoncé sans test\n- INV-3 : un énoncé — test :\n" + CriticalZones);

        Assert.Equal(1, exitCode);
        // Line numbers within the section, never the text of the issue.
        Assert.Equal(
            "## Invariants, line 3: not `INV-<n> : <statement> — test : <test name>`\n"
            + "## Invariants, line 4: not `INV-<n> : <statement> — test : <test name>`\n",
            output);
    }

    [Fact]
    public void AcceptsNoCriticalZoneOnly()
    {
        Assert.Equal((0, ""), RunDesignReady(Files + Invariants + "## Zones critiques\n\nAucune.\n"));

        var (exitCode, output) = RunDesignReady("## Fichiers\n\nAucune\n" + "## Invariants\n\n- aucune\n" + CriticalZones);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "## Fichiers: `Aucune` is only accepted for ## Zones critiques\n"
            + "## Invariants: `Aucune` is only accepted for ## Zones critiques\n",
            output);
    }

    // The test project copies scripts/design-ready next to its binaries (Diffview.Tests.csproj).
    private static (int ExitCode, string Output) RunDesignReady(string body)
    {
        var startInfo = new ProcessStartInfo("node")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "scripts", "design-ready"));

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        process.StandardInput.Write(body);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("scripts/design-ready did not exit within one minute.");
        }
        return (process.ExitCode, output + error.Result);
    }
}
