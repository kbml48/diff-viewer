using Diffview.Analyses.FlaggedFiles;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Analyses.FlaggedFilesCited;

// The fourth readability rule of SPEC-V1.md ("Fichiers signalés mentionnés"): every control file or critical point
// changed by the branch (classification of FlaggedFiles) must be cited, by its path or one of its parent folders,
// in the message (title, body or trailers) of at least one commit that touches it. One Failure per uncited file.
// A renamed file may be cited by its old or its new path, and a commit touches it when it changes either path:
// the old path can be the one that made the file flagged (`.env` moved to `notes.txt`).
internal sealed class FlaggedFilesCitedAnalysis : IAnalysis
{
    // Separate the words of a message. Path characters ('/', '.', '-', '_'…) are not separators, so that
    // `scripts/check` does not cite `scripts/check-commit-msg`; a sentence end ("in scripts/check.") is trimmed
    // from the word instead.
    private static readonly char[] _separators =
        [' ', '\t', '\n', '\r', '`', '"', '\'', '(', ')', '[', ']', '{', '}', '<', '>', ',', ';', ':', '!', '?', '*'];

    public string Id => "flagged-files-cited";

    public AnalysisResult Run(Review review)
    {
        var findings = new List<Finding>();
        foreach (var file in review.Files.Where(file => FileFlags.Classify(file) is not null))
        {
            string[] paths = file.OldPath is null ? [file.Path] : [file.Path, file.OldPath];
            var cited = review.Commits
                .Where(commit => commit.Files.Any(touched => paths.Contains(touched.Path, StringComparer.Ordinal)))
                .Any(commit => Words(commit).Overlaps(paths.SelectMany(Citations)));
            if (!cited)
            {
                findings.Add(new Finding(
                    Severity.Failure,
                    "Flagged file not cited: no commit that touches it cites its path or a parent folder in its message.",
                    file.Path));
            }
        }
        return new AnalysisResult(Id, findings);
    }

    // The path itself and each parent folder, all without a final '/'.
    private static IEnumerable<string> Citations(string path)
    {
        for (var end = path.Length; end > 0; end = path.LastIndexOf('/', end - 1))
        {
            yield return path[..end];
        }
    }

    // Words compare exactly (ordinal): Git paths are case-sensitive. A final '/' is dropped, so a folder is cited
    // with or without it.
    private static HashSet<string> Words(Commit commit)
    {
        var message = string.Join('\n',
            [commit.Title, commit.Body, .. commit.Trailers.Select(trailer => $"{trailer.Key}: {trailer.Value}")]);
        return message.Split(_separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.TrimEnd('.').TrimEnd('/'))
            .Where(word => word.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
    }
}
