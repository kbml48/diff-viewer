using Diffview.Git;

namespace Diffview.Model;

// The input of every analysis (ARCHITECTURE.md, "Shared model"): what is reviewed, built once per command.
internal sealed record Review(
    ReviewRange Range,
    IReadOnlyList<ChangedFile> Files,
    IReadOnlyList<Commit> Commits,
    IRepositoryReader Repository)
{
    // Throws ReviewRangeException when the range cannot be computed, then GitCommandException or
    // GitNotFoundException when Git fails, InvalidDataException when its output is unexpected:
    // the CLI reports any exception with exit code 2.
    public static Review Load(GitRunner git, string? branch, string? baseRef)
    {
        var range = ReviewRange.Resolve(git, branch, baseRef);
        return new Review(
            range,
            ChangedFileReader.Read(git, range),
            CommitReader.Read(git, range),
            new GitRepositoryReader(git, range.GitCommonDir));
    }
}
