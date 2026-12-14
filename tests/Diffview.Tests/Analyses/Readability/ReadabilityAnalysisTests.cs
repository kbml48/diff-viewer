using Diffview.Analyses.Readability;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Tests.Analyses.Readability;

public class ReadabilityAnalysisTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private static AnalysisResult Run(params Commit[] commits) =>
        new ReadabilityAnalysis().Run(new Review(
            new ReviewRange("feature", "b", "main", "a", "a", "/common"), [], commits, new NoFiles()));

    private static Commit Commit(string title, string body = "Why the change is made.", string sha = Sha) =>
        new(sha, title, body, [], []);

    // The start of a message up to the rule it reports: '<short sha> "<title>": the <rule>'.
    private static string MessageUpToRule(Finding finding)
    {
        var marker = finding.Message.IndexOf("\": the ", StringComparison.Ordinal);
        Assert.True(marker >= 0, $"No rule in the message '{finding.Message}'.");
        var ruleStart = marker + "\": the ".Length;
        return finding.Message[..ruleStart] + finding.Message[ruleStart..].Split(' ')[0];
    }

    // The rules broken by each message: "title", "summary", "body".
    public static TheoryData<string, string, string[]> Messages => new()
    {
        { "feat: add the readability analysis", "Why.", [] },
        { "fix(git): read renamed files", "Why.", [] },
        { "ci(a b): run the tests twice", "Why.", [] },
        { "feat: two words", "Why.", ["summary"] },
        { "feat:   only  two  ", "Why.", ["summary"] },
        { "chore: wip", "Why.", ["summary"] },
        { "Feat: add the analysis", "Why.", ["title"] },
        { "feature: add the analysis", "Why.", ["title"] },
        { "feat add the analysis", "Why.", ["title"] },
        { "feat:add the analysis", "Why.", ["title"] },
        { "feat(): add the analysis", "Why.", ["title"] },
        { "feat(a(b)): add the analysis", "Why.", ["title"] },
        { "feat: ", "Why.", ["title"] },
        { "Add a file", "Why.", ["title"] },
        { "feat: add the analysis", "", ["body"] },
        { "feat: add the analysis", " \n\t", ["body"] },
        { "wip", "", ["title", "body"] },
        { "docs: fix", "", ["summary", "body"] },
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void EachBrokenRuleIsOneFailure(string title, string body, string[] brokenRules)
    {
        var result = Run(Commit(title, body));

        Assert.Equal("readability", result.Id);
        Assert.All(result.Findings, finding => Assert.Equal(Severity.Failure, finding.Severity));
        Assert.All(result.Findings, finding => Assert.Null(finding.Path));
        Assert.Equal(brokenRules.Select(rule => $"0123456 \"{title}\": the {rule}"), result.Findings.Select(MessageUpToRule));
    }

    // Single-word blacklisted summaries are already too short: a longer one cannot be in the blacklist.
    [Theory]
    [InlineData("fix")]
    [InlineData("WIP")]
    [InlineData("Cleanup")]
    [InlineData("  updates ")]
    public void ABlacklistedSummaryIsVagueWhateverItsCase(string summary)
    {
        var result = Run(Commit($"refactor: {summary}"));

        Assert.Contains("the summary must have at least 3 words and not be vague", Assert.Single(result.Findings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryCommitIsCheckedInOrder()
    {
        var result = Run(
            Commit("feat: a good title here", sha: "aaaaaaaaaa"),
            Commit("bad", sha: "bbbbbbbbbb"),
            Commit("feat: a good title here", sha: "cccccccccc"),
            Commit("worse", "", sha: "dddddddddd"));

        Assert.Equal(
            ["bbbbbbb \"bad\": the title", "ddddddd \"worse\": the title", "ddddddd \"worse\": the body"],
            result.Findings.Select(MessageUpToRule));
    }

    [Fact]
    public void NoCommitMeansNoFinding()
    {
        Assert.Empty(Run().Findings);
    }
}
