using Diffview.Git;

namespace Diffview.Analyses.Volume;

// The review volume (SPEC-V1.md, "Volume de revue"): added + deleted lines, raw, lockfiles excluded.
// Also used by the Split analysis (ARCHITECTURE.md, invariant 4) for the volume of a commit or a folder.
internal static class ReviewVolume
{
    public const int ComfortableLimit = 200;
    public const int DifficultLimit = 400;

    // Git already counts 0 lines for pure renames and binaries; only lockfiles need excluding here.
    public static int LinesOf(string gitPath, int additions, int deletions) =>
        Lockfiles.IsLockfile(gitPath) ? 0 : additions + deletions;

    public static int Of(IEnumerable<ChangedFile> files) =>
        files.Sum(file => LinesOf(file.Path, file.Additions, file.Deletions));

    public static VolumeBand BandOf(int volume) => volume switch
    {
        <= ComfortableLimit => VolumeBand.Green,
        <= DifficultLimit => VolumeBand.Orange,
        _ => VolumeBand.Red,
    };

    // The first segment of a Git path, "." for a file at the repository root.
    public static string TopLevelFolderOf(string gitPath)
    {
        var slash = gitPath.IndexOf('/');
        return slash < 0 ? "." : gitPath[..slash];
    }
}

// 🟢 comfortable review, 🟠 difficult review, 🔴 too large (fails `check`).
internal enum VolumeBand
{
    Green,
    Orange,
    Red,
}
