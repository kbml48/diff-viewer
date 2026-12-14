using System.Text.RegularExpressions;
using Diffview.Model;

namespace Diffview.Analyses.Volume;

// Review volume and its indicators (SPEC-V1.md, "Volume de revue"). Only the volume band yields a
// finding; the indicators (files, dispersion, mixed natures) are details for the human.
internal sealed partial class VolumeAnalysis : IAnalysis
{
    // Types that accompany any change: they do not make a branch mix natures.
    private static readonly HashSet<string> _accompanyingTypes = new(StringComparer.Ordinal) { "test", "docs" };

    public string Id => "volume";

    public AnalysisResult Run(Review review)
    {
        var volume = ReviewVolume.Of(review.Files);
        var band = ReviewVolume.BandOf(volume);

        // A rename touches the folder it leaves as well as the one it enters.
        var folders = review.Files
            .SelectMany(file => file.OldPath is null ? [file.Path] : new[] { file.Path, file.OldPath })
            .Select(ReviewVolume.TopLevelFolderOf)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var commitTypes = review.Commits
            .Select(commit => CommitType().Match(commit.Title))
            .Where(match => match.Success)
            .Select(match => match.Groups["type"].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var mixesNatures = commitTypes.Count(type => !_accompanyingTypes.Contains(type)) >= 2;

        var details = new VolumeDetails(volume, band, review.Files.Count, folders, commitTypes, mixesNatures);
        return new AnalysisResult(Id, [FindingFor(volume, band)], details);
    }

    private static Finding FindingFor(int volume, VolumeBand band) => band switch
    {
        VolumeBand.Green => new Finding(
            Severity.Info,
            $"{volume} changed lines (lockfiles excluded): comfortable review (≤ {ReviewVolume.ComfortableLimit})."),
        VolumeBand.Orange => new Finding(
            Severity.Warning,
            $"{volume} changed lines (lockfiles excluded): difficult review (> {ReviewVolume.ComfortableLimit})."),
        _ => new Finding(
            Severity.Failure,
            $"{volume} changed lines (lockfiles excluded): too large (> {ReviewVolume.DifficultLimit}), split the branch."),
    };

    // The type of a `<type>(<scope>): <summary>` title. Whether it is an allowed type is checked by the
    // Readability analysis; titles without this shape have no type here.
    [GeneratedRegex(@"^(?<type>[A-Za-z]+)(\([^()]*\))?!?: ")]
    private static partial Regex CommitType();
}

// TopLevelFolders: first path segments of the changed files ("." for the repository root), old paths of
// renames included. CommitTypes: distinct types of the commit titles. MixesNatures: at least two distinct
// types other than `test` and `docs`.
internal sealed record VolumeDetails(
    int Volume,
    VolumeBand Band,
    int FileCount,
    IReadOnlyList<string> TopLevelFolders,
    IReadOnlyList<string> CommitTypes,
    bool MixesNatures);
