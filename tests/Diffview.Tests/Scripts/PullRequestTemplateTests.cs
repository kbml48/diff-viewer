using System.Text.RegularExpressions;

namespace Diffview.Tests.Scripts;

// Reads the real .github/pull_request_template.md and the task workflow files, copied next to the test
// binaries: finish.md tells the task session how to fill each section of the template.
public sealed partial class PullRequestTemplateTests
{
    private const string FoldedVerification = "<details><summary>Verification</summary>";

    [Fact]
    public void HasTheSectionsInOrder()
    {
        var template = Read(".github", "pull_request_template.md");

        Assert.Equal(["Result", "Design vs implementation", "Invariants", "Follow-ups"], Headings(template));
        var lines = template.Split('\n');
        var closes = Array.IndexOf(lines, "Closes #");
        var result = Array.IndexOf(lines, "## Result");
        var lastHeading = Array.IndexOf(lines, "## Follow-ups");
        var details = Array.IndexOf(lines, FoldedVerification);
        var detailsEnd = Array.LastIndexOf(lines, "</details>");
        Assert.InRange(closes, 0, result - 1);
        Assert.InRange(details, lastHeading + 1, detailsEnd - 1);
        Assert.Equal(Array.FindLastIndex(lines, line => line.Length > 0), detailsEnd);
    }

    [Fact]
    public void FinishCitesOnlyExistingSections()
    {
        var template = Read(".github", "pull_request_template.md");
        var sections = Headings(template).Append("Verification").ToList();
        Assert.Contains(FoldedVerification, template, StringComparison.Ordinal);

        // Step 7 of finish.md names the sections it fills in double quotes, and only them.
        var finish = Read(".opencode", "commands", "finish.md");
        var step = Step7().Match(finish);
        Assert.True(step.Success, "finish.md has no step 7");
        var cited = QuotedName().Matches(step.Value).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(sections, cited);
    }

    // design-check was renamed spec-review: no file of the task workflow may still launch or cite it.
    [Theory]
    [InlineData("AGENTS.md")]
    [InlineData(".github", "pull_request_template.md")]
    [InlineData(".opencode", "commands", "finish.md")]
    [InlineData(".opencode", "commands", "task.md")]
    [InlineData(".opencode", "commands", "design.md")]
    [InlineData(".opencode", "commands", "next-task.md")]
    [InlineData(".opencode", "commands", "orchestrate.md")]
    public void NoFileMentionsDesignCheck(params string[] path)
    {
        Assert.DoesNotContain("design-check", Read(path), StringComparison.Ordinal);
    }

    // The step template dropped `## Critères d'acceptation` for the scenarios of `## Ce qui change`
    // (D7, #204): no file of the task workflow may send an agent to read "acceptance criteria" alone.
    [Theory]
    [InlineData("AGENTS.md")]
    [InlineData(".github", "pull_request_template.md")]
    [InlineData(".opencode", "commands", "finish.md")]
    [InlineData(".opencode", "commands", "task.md")]
    [InlineData(".opencode", "commands", "design.md")]
    [InlineData(".opencode", "commands", "next-task.md")]
    [InlineData(".opencode", "commands", "orchestrate.md")]
    public void NoFileCitesAcceptanceCriteria(params string[] path)
    {
        Assert.DoesNotContain("acceptance criteria", Read(path), StringComparison.OrdinalIgnoreCase);
    }

    private static string Read(params string[] path) =>
        File.ReadAllText(Path.Combine([AppContext.BaseDirectory, .. path])).Replace("\r\n", "\n", StringComparison.Ordinal);

    // Level-2 headings outside fenced code blocks, in their order.
    private static List<string> Headings(string markdown)
    {
        var headings = new List<string>();
        var inFence = false;
        foreach (var line in markdown.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
            }
            else if (!inFence && line.StartsWith("## ", StringComparison.Ordinal))
            {
                headings.Add(line[3..].Trim());
            }
        }

        return headings;
    }

    [GeneratedRegex(@"^7\. .*?(?=^8\. )", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Step7();

    [GeneratedRegex("\"([^\"\n]+)\"")]
    private static partial Regex QuotedName();
}
