using System.Diagnostics;
using System.Text;

namespace Diffview.Tests.Scripts;

// Runs the real scripts/design-ready with node on issue bodies written to its stdin.
public sealed class DesignReadyScriptTests
{
    private const string Files = "## Fichiers\n\n- `scripts/a` : nouveau.\n";
    private const string Invariants = "## Invariants\n\n- INV-1 : un énoncé — test : `ATests.Holds`\n";
    private const string CriticalZones = "## Zones critiques\n\n- `scripts/a`, la boucle.\n";

    // The new format, around Invariants: what exists, the scenarios and decisions, then the three tiers.
    private const string Today = "## Aujourd'hui\n\n*Notions*\n- **A** : un script.\n";
    private const string Changes = "## Ce qui change\n\n- **S1** : un cas. → INV-1\n";
    private const string Decisions = "## Décisions\n\n- **D1 — Choix.** Pourquoi.\n";
    private const string Tier1 = "## Palier 1 : système\n\n- **A** [modifié].\n";
    private const string Tier2 = "## Palier 2 : composants\n\n- **`scripts/a`** [modifié] → P3-1\n";
    private const string Tier3 = "## Palier 3 : méthodes\n\n- **P3-1** `ATests.Holds` [ajouté].\n";
    private const string Size = "## Taille estimée\n\n~50 lignes.\n";
    private const string NewDesign = Today + Changes + Decisions + Tier1 + Tier2 + Tier3 + Invariants + Size;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AcceptsACompleteDesign(bool asSource)
    {
        // As GitHub stores it: CRLF line endings, template comments left, other sections around it.
        // A heading inside a code block is text, the first section of a title wins, a level-1 title
        // ends a section, and an invariant may be numbered, checked, with an en dash or French spaces.
        var body = ("## Objectif\n\n```\n## Invariants\n```\n\n" + Files + "<!-- Un commentaire. -->\n" + Invariants
            + "1. INV-2 : un autre \u2013 test\u00a0: `ATests.AlsoHolds` (à créer)\n- [x] INV-3 : x - test : `T`\n"
            + CriticalZones + "## Fichiers\n\n# Annexe\n\nTexte libre.\n")
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        var (exitCode, output) = RunDesignReady(body, asSource);

        Assert.Equal(0, exitCode);
        Assert.Equal("design: complete\n", output);
    }

    [Fact]
    public void AcceptsACompleteNewDesign()
    {
        // As GitHub stores it: CRLF line endings, template comments left. Titles are recognised by
        // their beginning, the apostrophe may be typographic, and the tests are cited in Palier 3; a
        // Unicode line separator in an invariant is text. Scenarios and elements are numbered, bold or
        // not, with gaps; a scenario may name several invariants in a sub-item, with `->`.
        var body = ("## Aujourd\u2019hui (en bref)\n\n<!-- Une aide. -->\n- x\n" + Changes
            + "* S3 : un autre cas.\n  - Après : x. -> INV-2, INV-1\n\nTexte libre.\n- [ ] S4 → **INV-2**\n"
            + "```\n- un exemple\n```\n" + Decisions
            + "## Palier 1\n\nUn seul bloc change.\n" + Tier2 + Tier3 + "- P3-3 `ATests.AlsoHolds`.\n"
            + Invariants + "1. INV-2 : un autre \u2013 test\u00a0: `ATests.AlsoHolds` (à créer)\u2028suite\n"
            + "## Taille estimée (lockfiles exclus)\n\n~50.\n")
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        Assert.Equal((0, "design: complete\n"), RunDesignReady(body));
    }

    [Fact]
    public void AcceptsBothFormatsInOneBody()
    {
        Assert.Equal((0, "design: complete\n"), RunDesignReady(Files + CriticalZones + NewDesign));
    }

    [Fact]
    public void ListsOnlyNewSectionsWhenNeitherIsComplete()
    {
        // The former format lacks ## Zones critiques: only what the new format misses is listed.
        var (exitCode, output) = RunDesignReady(Files + Invariants);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "missing section: ## Aujourd'hui\nmissing section: ## Ce qui change\nmissing section: ## Décisions\n"
            + "missing section: ## Palier 1\nmissing section: ## Palier 2\nmissing section: ## Palier 3\n"
            + "INV-1: test not in ## Palier 3\nmissing section: ## Taille estimée\n",
            output);
    }

    [Fact]
    public void RejectsAMissingSection()
    {
        // A level-3 title is not the section, and a section missing alone is named alone.
        var (exitCode, output) = RunDesignReady(
            "### Aujourd'hui\n\n- x\n" + Changes + Decisions + Tier1 + Tier2 + Tier3 + Invariants + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal("missing section: ## Aujourd'hui\n", output);

        // `## Palier 20` does not stand for `## Palier 2`.
        Assert.Equal(
            (1, "missing section: ## Palier 2\n"),
            RunDesignReady(Today + Changes + Decisions + Tier1 + "## Palier 20\n\n- x\n" + Tier3 + Invariants + Size));
    }

    [Fact]
    public void RejectsAnEmptySection()
    {
        // The issue template, still unfilled, then an empty list item and a comment left open.
        var template = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ".github", "ISSUE_TEMPLATE", "step.md"));

        var (exitCode, output) = RunDesignReady(template + "\n- [ ]\n1.\n<!-- non fermé\n- a\n");

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "empty section: ## Aujourd'hui\nempty section: ## Ce qui change\nempty section: ## Décisions\n"
            + "empty section: ## Palier 1\nempty section: ## Palier 2\nempty section: ## Palier 3\n"
            + "empty section: ## Invariants\nempty section: ## Taille estimée\n",
            output);
    }

    [Fact]
    public void RejectsAnInvariantWithoutTest()
    {
        // A scenario may name a malformed invariant: only its line is reported, not the scenario too.
        var (exitCode, output) = RunDesignReady(
            Today + Changes + "- S2 : x. → INV-2\n" + Decisions + Tier1 + Tier2 + Tier3 + Invariants
            + "- INV-2 : un énoncé sans test\n- INV-3 : un énoncé — test :\n  sur deux lignes — test : `T`\n" + Size);

        Assert.Equal(1, exitCode);
        // Line numbers within the section, never the text of the issue.
        Assert.Equal(
            "## Invariants, line 3: not `INV-<n> : <statement> — test : <test name>` on one line\n"
            + "## Invariants, line 4: not `INV-<n> : <statement> — test : <test name>` on one line\n"
            + "## Invariants, line 5: not `INV-<n> : <statement> — test : <test name>` on one line\n",
            output);
    }

    [Fact]
    public void RejectsAnInvariantTestMissingFromPalier3()
    {
        // The test is the first text between backticks after `test :`, found as a whole name; a test
        // cited elsewhere in the body or in the statement, without backticks, or a manual test
        // without its proof, does not count.
        var (exitCode, output) = RunDesignReady(
            Today + Changes + Decisions + Tier1 + Tier2 + Tier3 + Invariants
            + "- INV-2 : `ATests.Holds` encore — test : `ATests.Missing` puis `ATests.Holds`\n"
            + "- INV-3 : x — test : ATests.Holds\n- INV-4 : y — test : `Tests.Holds`\n- INV-5 : z — test : manuel\n"
            + "- INV-6 : z — test : manuel ( )\n"
            + Size + "\n`ATests.Missing`\n");

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "INV-2: test not in ## Palier 3\nINV-3: test not in ## Palier 3\nINV-4: test not in ## Palier 3\n"
            + "INV-5: test not in ## Palier 3\nINV-6: test not in ## Palier 3\n",
            output);
    }

    [Fact]
    public void RejectsAnUnnumberedScenario()
    {
        // A top-level item is named by its line within the section; a sub-item needs no number, and
        // `S12` or `**Scénario**` is not `S1`.
        var (exitCode, output) = RunDesignReady(Today + Changes + "  - Après : sans numéro.\n- Un cas. → INV-1\n"
            + "- **Scénario** → INV-1\n- S1x → INV-1\n" + Decisions + Tier1 + Tier2 + Tier3 + Invariants + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "## Ce qui change, line 4: not numbered S<n>\n## Ce qui change, line 5: not numbered S<n>\n"
            + "## Ce qui change, line 6: not numbered S<n>\n",
            output);

        // A section with no top-level item, only prose or indented items, names its first line.
        Assert.Equal(
            (1, "## Ce qui change, line 2: not numbered S<n>\n## Palier 3, line 3: not numbered P3-<n>\n"),
            RunDesignReady(Today + "## Ce qui change\n\nS1 : un cas. → INV-1\n" + Decisions + Tier1 + Tier2
                + "## Palier 3\n\n\n - **P3-1** `ATests.Holds`.\n" + Invariants + Size));
    }

    [Fact]
    public void RejectsAScenarioWithoutProof()
    {
        // An invariant named without an arrow is not a proof, nor is an indented line after a paragraph
        // that ends the scenario; a duplicate scenario is named.
        var (exitCode, output) = RunDesignReady(Today + Changes + "- **S2** : prouvé par INV-1.\n  - Après : x.\n"
            + "Texte libre.\n  → INV-1\n"
            + "- S1 : encore. → INV-1\n" + Decisions + Tier1 + Tier2 + Tier3 + Invariants + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal("S1: duplicate\nS2: no INV-<n> named\n", output);
    }

    [Fact]
    public void RejectsAProofToAnUnknownInvariant()
    {
        var (exitCode, output) = RunDesignReady(Today + "## Ce qui change\n\n- **S1** : un cas. → INV-99, INV-1\n"
            + Decisions + Tier1 + Tier2 + Tier3 + Invariants + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal("S1: INV-99 not in ## Invariants\n", output);
    }

    [Fact]
    public void RejectsAnUnnumberedOrDuplicatePalier3Element()
    {
        var (exitCode, output) = RunDesignReady(Today + Changes + Decisions + Tier1 + Tier2 + Tier3
            + "- Sans numéro.\n  - Après : x.\n- **P3-2** a.\n1. P3-2 b.\n" + Invariants + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal("## Palier 3, line 3: not numbered P3-<n>\nP3-2: duplicate\n", output);
    }

    [Fact]
    public void IgnoresNumbersInTheOldFormat()
    {
        // A complete former format passes even when the new sections it also holds are not numbered.
        Assert.Equal(
            (0, "design: complete\n"),
            RunDesignReady(Files + Invariants + CriticalZones + "## Ce qui change\n\n- Un cas.\n"
                + "## Palier 3\n\n- Une méthode.\n"));
    }

    [Theory]
    [InlineData("## Fichiers\n\n<!-- vide -->\n" + Invariants + CriticalZones)]
    [InlineData(Files + "## Invariants\n\nAucune.\n" + CriticalZones)]
    [InlineData(Files + "## Invariants\n\n- INV-1 : sans test\n" + CriticalZones)]
    public void RejectsAnIncompleteFormerDesign(string body)
    {
        // Each rule of the former format still holds; its problems are not listed, the new format's are.
        var (exitCode, output) = RunDesignReady(body);

        Assert.Equal(1, exitCode);
        Assert.StartsWith("missing section: ## Aujourd'hui\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void AcceptsAManualInvariant()
    {
        // A test may also end a sentence of Palier 3.
        var body = Today + Changes + Decisions + Tier1 + Tier2 + Tier3 + "- **P3-2** vérifie ATests.Ends.\n" + Invariants
            + "- INV-2 : le modèle — test : manuel (`step.md` cité dans la PR)\n"
            + "- INV-3 : une fin de phrase — test : `ATests.Ends`\n" + Size;

        Assert.Equal((0, "design: complete\n"), RunDesignReady(body));
    }

    [Fact]
    public void AcceptsNoCriticalZoneOnly()
    {
        Assert.Equal((0, "design: complete\n"), RunDesignReady(Files + Invariants + "## Zones critiques\n\nAucune.\n"));

        // `Aucune` is refused in the former ## Fichiers and in any section of the new format.
        var (exitCode, output) = RunDesignReady(
            "## Fichiers\n\nAucune\n" + CriticalZones + Today + Changes + "## Décisions\n\nAucune.\n"
            + Tier1 + Tier2 + Tier3 + "## Invariants\n\n- Aucun\n" + Size);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "S1: INV-1 not in ## Invariants\n## Décisions: `Aucune` is not accepted\n"
            + "## Invariants: `Aucune` is not accepted\n",
            output);
    }

    // The test project copies scripts/design-ready next to its binaries (Diffview.Tests.csproj).
    // asSource: run it as the commands do, `node -e "<source>"`, with its `#!` line.
    private static (int ExitCode, string Output) RunDesignReady(string body, bool asSource = false)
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
        var script = Path.Combine(AppContext.BaseDirectory, "scripts", "design-ready");
        if (asSource)
        {
            startInfo.ArgumentList.Add("-e");
            startInfo.ArgumentList.Add(File.ReadAllText(script));
        }
        else
        {
            startInfo.ArgumentList.Add(script);
        }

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
