using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class FileDiffReaderTests
{
    // Paths of the range start at the repository root, whatever the directory diffview runs from.
    [Fact]
    public void TheDiffIsReadFromASubfolderToo()
    {
        using var repo = new TestRepo();
        repo.WriteFile("src/x.txt", "a\n");
        repo.Commit("Add a nested file", "Commit of main.");
        repo.CreateBranch("feature");
        repo.WriteFile("src/x.txt", "b\n");
        repo.Commit("Change the nested file", "Commit of the branch.");
        var git = repo.GitAt(Path.Combine(repo.RepositoryPath, "src"));
        var range = ReviewRange.Resolve(git, branch: null, baseRef: "main");

        var diff = FileDiffReader.Read(git, range, ChangedFileReader.Read(git, range).Single());

        Assert.Equal(["a", "b"], diff.Hunks.Single().Lines.Select(line => line.Text));
    }
}
