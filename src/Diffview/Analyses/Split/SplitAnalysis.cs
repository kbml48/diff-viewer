using Diffview.Analyses.Volume;
using Diffview.Model;

namespace Diffview.Analyses.Split;

// Split suggestions for a branch in the 🟠 or 🔴 volume band (SPEC-V1.md, "Volume de revue"): the volume of
// each commit and of each top-level folder, so that the human sees where the branch could be cut. Nothing in
// 🟢. The volume is the one of the Volume analysis (ReviewVolume, ARCHITECTURE.md invariant 4), lockfiles excluded.
internal sealed class SplitAnalysis : IAnalysis
{
    private const int ShortShaLength = 7;

    public string Id => "split";

    public AnalysisResult Run(Review review)
    {
        if (ReviewVolume.BandOf(ReviewVolume.Of(review.Files)) == VolumeBand.Green)
        {
            return new AnalysisResult(Id, []);
        }

        // A single commit cannot be split along commits: that suggestion only applies from two commits on.
        List<CommitVolume> byCommit = review.Commits.Count < 2
            ? []
            : [.. review.Commits.Select(commit => new CommitVolume(
                commit.Sha,
                commit.Title,
                commit.Files.Sum(file => ReviewVolume.LinesOf(file.Path, file.Additions, file.Deletions))))];

        // Lines count in the folder of the new path. Folders without any counted line (only lockfiles, pure
        // renames or binaries) would not lighten the branch: they are left out. A single folder is still shown:
        // its volume tells the human that the split has to happen inside it.
        var byFolder = review.Files
            .GroupBy(file => ReviewVolume.TopLevelFolderOf(file.Path), StringComparer.Ordinal)
            .Select(group => new FolderVolume(group.Key, ReviewVolume.Of(group)))
            .Where(folder => folder.Volume > 0)
            .OrderByDescending(folder => folder.Volume)
            .ThenBy(folder => folder.Folder, StringComparer.Ordinal)
            .ToList();

        var details = new SplitDetails(byCommit, byFolder);
        return new AnalysisResult(Id, [new Finding(Severity.Info, MessageFor(details))], details);
    }

    // One line for `check`, e.g. "Split suggestion: by commit (1a2b3c4 250, 5d6e7f8 100) or by top-level
    // folder (src 300, tests 50), in changed lines."
    private static string MessageFor(SplitDetails details)
    {
        var folders = $"by top-level folder ({string.Join(", ", details.ByFolder.Select(f => $"{f.Folder} {f.Volume}"))})";
        var commits = details.ByCommit.Count == 0
            ? ""
            : $"by commit ({string.Join(", ", details.ByCommit.Select(c => $"{ShortSha(c.Sha)} {c.Volume}"))}) or ";
        return $"Split suggestion: {commits}{folders}, in changed lines.";
    }

    private static string ShortSha(string sha) => sha.Length <= ShortShaLength ? sha : sha[..ShortShaLength];
}

// ByCommit: every commit of the branch, oldest first, empty when the branch has fewer than two commits.
// ByFolder: top-level folders ("." for the repository root) with at least one counted line, largest first,
// ties by name. Volumes are changed lines, lockfiles excluded. Commit volumes need not add up to the branch
// volume: a change reverted by a later commit counts in both commits but not in the branch.
internal sealed record SplitDetails(IReadOnlyList<CommitVolume> ByCommit, IReadOnlyList<FolderVolume> ByFolder);

internal sealed record CommitVolume(string Sha, string Title, int Volume);

internal sealed record FolderVolume(string Folder, int Volume);
