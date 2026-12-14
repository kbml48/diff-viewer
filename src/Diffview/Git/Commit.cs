namespace Diffview.Git;

// A non-merge commit of MergeBase..BranchSha (SPEC-V1.md, "Convention de commit", "Contrôles de
// lisibilité" and "Vue des commits"). Title is the first paragraph of the message, as Git's %s joins it.
// Body is the rest of the message without its trailer block, without surrounding blank lines and trailing
// spaces: empty when the commit has no body. Trailers are the ones Git recognises (`git interpret-trailers`),
// in order, repeated keys kept, folded values unfolded. Like Git, a last paragraph with a Git-generated
// trailer (Signed-off-by…) and at least 25% trailers is a trailer block: its other lines are in neither. Files are the files the commit changes against its parent.
internal sealed record Commit(
    string Sha,
    string Title,
    string Body,
    IReadOnlyList<Trailer> Trailers,
    IReadOnlyList<CommitFile> Files);

internal sealed record Trailer(string Key, string Value);

// Path is the path after the commit ('/' separators), the new path of a rename. Additions and
// Deletions are 0 for pure renames and binaries.
internal sealed record CommitFile(string Path, int Additions, int Deletions);
