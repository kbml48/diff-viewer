using Diffview.Git;

namespace Diffview.Output;

// One element of the JSON of /api/commits (ARCHITECTURE.md, "Server / web boundary"; SPEC-V1.md, "Vue des
// commits"), serialized with JsonOutput.Options. The list is in the order of Review.Commits: oldest first.
// Renaming, adding or removing a property changes the contract of the web view.
// body: without the trailer block, empty when the commit has none. trailers: in order, repeated keys kept.
// files: the files the commit changes against its parent, path after rename.
internal sealed record CommitDto(string Sha, string Title, string Body, IReadOnlyList<TrailerDto> Trailers, IReadOnlyList<CommitFileDto> Files)
{
    public static CommitDto From(Commit commit) => new(
        commit.Sha,
        commit.Title,
        commit.Body,
        [.. commit.Trailers.Select(trailer => new TrailerDto(trailer.Key, trailer.Value))],
        [.. commit.Files.Select(file => new CommitFileDto(file.Path, file.Additions, file.Deletions))]);
}

internal sealed record TrailerDto(string Key, string Value);

// additions and deletions are 0 for pure renames and binaries.
internal sealed record CommitFileDto(string Path, int Additions, int Deletions);
