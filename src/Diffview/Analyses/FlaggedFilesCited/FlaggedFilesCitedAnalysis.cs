using Diffview.Analyses.FlaggedFiles;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Analyses.FlaggedFilesCited;

// The fourth readability rule of SPEC-V1.md ("Fichiers signalés mentionnés"): every control file or critical point
// changed by the branch (classification of FlaggedFiles) must be cited, by its path or any of its parent folders
// (issue #80: "l'un de ses dossiers parents"), in the message (title, body or trailers) of at least one commit that
// touches it. One Failure per uncited file. A renamed file may be cited by its old or its new path, and a commit
// touches it when it changes either path: the old path can be the one that made the file flagged (`.env` moved to
// `notes.txt`). Merge commits are not reviewed (Commit), so a file changed only by a merge needs a new commit.
internal sealed class FlaggedFilesCitedAnalysis : IAnalysis
{
    private const int ShortShaLength = 7;

    // Delimit a citation, with whitespace. Path characters ('/', '.', '-', '_'…) are not delimiters, so that
    // `scripts/check` does not cite `scripts/check-commit-msg`; a sentence end ("in scripts/check.") is allowed
    // after a citation instead.
    private const string Delimiters = "`\"'()[]{}<>,;:!?*=|#—–";

    public string Id => "flagged-files-cited";

    public AnalysisResult Run(Review review)
    {
        var findings = new List<Finding>();
        foreach (var file in review.Files.Where(file => FileFlags.Classify(file) is not null))
        {
            string[] paths = file.OldPath is null ? [file.Path] : [file.Path, file.OldPath];
            var touching = review.Commits
                .Where(commit => commit.Files.Any(touched => paths.Contains(touched.Path, StringComparer.Ordinal)))
                .ToList();
            var citations = paths.SelectMany(Citations).ToList();
            if (!touching.Any(commit => citations.Any(citation => Cites(Message(commit), citation))))
            {
                var renamed = file.OldPath is null ? "" : $" (renamed from {file.OldPath})";
                var shas = string.Join(", ", touching.Select(commit => commit.Sha[..Math.Min(ShortShaLength, commit.Sha.Length)]));
                findings.Add(new Finding(
                    Severity.Failure,
                    $"Flagged file{renamed} not cited: cite its path or a parent folder in the message of a commit that touches it ({shas}).",
                    file.Path));
            }
        }
        return new AnalysisResult(Id, findings);
    }

    private static string Message(Commit commit) => string.Join('\n',
        [commit.Title, commit.Body, .. commit.Trailers.Select(trailer => $"{trailer.Key}: {trailer.Value}")]);

    // The path itself and each parent folder, all without a final '/'.
    private static IEnumerable<string> Citations(string path)
    {
        for (var end = path.Length; end > 0; end = path.LastIndexOf('/', end - 1))
        {
            yield return path[..end];
        }
    }

    // Searched in the raw message rather than in split words, so that a path holding a space or a delimiter can still
    // be cited. Ordinal: Git paths are case-sensitive. After the citation: an optional '/' (a folder is cited with or
    // without it), optional '.' (sentence end), then a delimiter or the end of the message.
    private static bool Cites(string message, string citation)
    {
        for (var start = message.IndexOf(citation, StringComparison.Ordinal); start >= 0;
             start = message.IndexOf(citation, start + 1, StringComparison.Ordinal))
        {
            var end = start + citation.Length;
            if (end < message.Length && message[end] == '/')
            {
                end++;
            }
            while (end < message.Length && message[end] == '.')
            {
                end++;
            }
            if ((start == 0 || IsDelimiter(message[start - 1])) && (end == message.Length || IsDelimiter(message[end])))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsDelimiter(char character) => char.IsWhiteSpace(character) || Delimiters.Contains(character);
}
