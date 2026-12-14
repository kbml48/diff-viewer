namespace Diffview.Git;

// A file changed between the merge-base and the tip of the reviewed branch (SPEC-V1.md, "Volume de
// revue" and "Fichiers à signaler"). Path is the new path ('/' separators); OldPath is set for renames
// only. Additions and Deletions are 0 for pure renames and binaries. NewBlobSize is the size in bytes
// of the new content, null when the file is deleted or is a submodule (its new object is a commit).
internal sealed record ChangedFile(
    string Path,
    string? OldPath,
    ChangeStatus Status,
    int Additions,
    int Deletions,
    bool IsBinary,
    long? NewBlobSize)
{
    public bool IsLockfile => Lockfiles.IsLockfile(Path);
}

internal enum ChangeStatus
{
    Added,
    Modified,
    Deleted,
    Renamed,
}
