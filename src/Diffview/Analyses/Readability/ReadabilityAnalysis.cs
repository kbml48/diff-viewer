using System.Text.RegularExpressions;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Analyses.Readability;

// The commit message rules of SPEC-V1.md ("Contrôles de lisibilité"): title format, summary not vague, body
// present. Each broken rule is one Failure per commit; the fourth rule (flagged files cited) is FlaggedFilesCited.
// Same rules as scripts/check-commit-msg, which the CI and the commit-msg hook run until diffview replaces it,
// except where Commit differs from the script (multi-line title, trailer detection): issue #132.
internal sealed class ReadabilityAnalysis : IAnalysis
{
    // The standard lists of the contract (ARCHITECTURE.md, invariant 6): defined here only.
    public static IReadOnlyList<string> CommitTypes { get; } =
        ["feat", "fix", "refactor", "test", "docs", "chore", "perf", "build", "ci"];

    public static IReadOnlyList<string> VagueSummaries { get; } =
        ["fix", "fixes", "wip", "update", "updates", "changes", "misc", "cleanup", "tmp", "test"];

    // Built on first use, so it never depends on the declaration order of the static members. Case-sensitive like
    // the script: "Feat: ..." is not a valid type. \z, not $, which also matches before a final "\n".
    private static readonly Lazy<Regex> _titlePattern = new(() => new Regex(
        $@"\A({string.Join('|', CommitTypes.Select(Regex.Escape))})(\([^()]+\))?: (?<summary>.+)\z",
        RegexOptions.CultureInvariant));

    private const int MinimumSummaryWords = 3;
    private const int ShortShaLength = 7;

    public string Id => "readability";

    public AnalysisResult Run(Review review) =>
        new(Id, review.Commits.SelectMany(Check).ToList());

    private static IEnumerable<Finding> Check(Commit commit)
    {
        var label = $"{commit.Sha[..Math.Min(ShortShaLength, commit.Sha.Length)]} \"{commit.Title}\"";
        var title = _titlePattern.Value.Match(commit.Title);
        if (!title.Success)
        {
            // Without a valid title there is no summary to judge: the summary rule is not reported on top.
            yield return Failure($"{label}: the title must be '<type>(<scope>): <summary>' with <type> in {string.Join(", ", CommitTypes)}");
        }
        else if (IsVague(title.Groups["summary"].Value))
        {
            yield return Failure($"{label}: the summary must have at least {MinimumSummaryWords} words and not be vague");
        }
        // Body holds no trailer (Commit): a message with only trailers after its title has no body.
        if (string.IsNullOrWhiteSpace(commit.Body))
        {
            yield return Failure($"{label}: the body is missing, explain why the change is made");
        }
    }

    // Words are separated by any whitespace, as `wc -w` counts them in scripts/check-commit-msg.
    private static bool IsVague(string summary) =>
        summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length < MinimumSummaryWords
        || VagueSummaries.Contains(summary.Trim(), StringComparer.OrdinalIgnoreCase);

    private static Finding Failure(string message) => new(Severity.Failure, message);
}
