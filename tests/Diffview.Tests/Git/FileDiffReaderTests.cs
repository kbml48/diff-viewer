using Diffview.Git;

namespace Diffview.Tests.Git;

// Against real Git: the diff of each kind of change, as FileDiffReader asks for it.
public sealed class FileDiffReaderTests : IDisposable
{
    private const string SubmoduleCommit = "1111111111111111111111111111111111111111";

    private readonly TestRepo _repo = new();

    public FileDiffReaderTests()
    {
        _repo.WriteFile("kept.txt", "1\n2\n3\n");
        _repo.WriteFile("gone.txt", "g\n");
        _repo.WriteFile("src/x.txt", "a\n");
        _repo.Commit("Add the first files", "Commit of main.");
        _repo.CreateBranch("feature");
    }

    public void Dispose() => _repo.Dispose();

    private FileDiff ReadDiff(string path)
    {
        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: "main");
        return FileDiffReader.Read(_repo.Git, range, ChangedFileReader.Read(_repo.Git, range).Single(file => file.Path == path));
    }

    private static IEnumerable<DiffLine> Lines(FileDiff diff) => diff.Hunks.SelectMany(hunk => hunk.Lines);

    // A gitlink to a commit absent from the repository, as a submodule usually is, that .gitmodules asks Git
    // to ignore. Staged after TestRepo.Commit's `add --all`, which would unstage it: committed by the caller.
    private void StageSubmodule()
    {
        _repo.WriteFile(".gitmodules", "[submodule \"lib\"]\n\tpath = lib\n\turl = ./lib\n\tignore = all\n");
        _repo.Git.Run("add", ".gitmodules");
        _repo.Git.Run("update-index", "--add", "--cacheinfo", $"160000,{SubmoduleCommit},lib");
    }

    // Paths of the range start at the repository root, whatever the directory diffview runs from.
    [Fact]
    public void TheDiffIsReadFromASubfolderToo()
    {
        _repo.WriteFile("src/x.txt", "b\n");
        _repo.Commit("Change the nested file", "Commit of the branch.");
        var git = _repo.GitAt(Path.Combine(_repo.RepositoryPath, "src"));
        var range = ReviewRange.Resolve(git, branch: null, baseRef: "main");

        var diff = FileDiffReader.Read(git, range, ChangedFileReader.Read(git, range).Single());

        Assert.Equal(["a", "b"], Lines(diff).Select(line => line.Text));
    }

    [Fact]
    public void AnAddedFileHasOnlyAdditions()
    {
        _repo.WriteFile("new.txt", "x\ny\n");
        _repo.Commit("Add a file", "Commit of the branch.");

        var diff = ReadDiff("new.txt");

        Assert.Equal("@@ -0,0 +1,2 @@", diff.Hunks.Single().Header);
        Assert.Equal([new DiffLine(DiffLineKind.Addition, null, 1, "x", false), new DiffLine(DiffLineKind.Addition, null, 2, "y", false)], Lines(diff));
    }

    [Fact]
    public void ADeletedFileHasOnlyDeletions()
    {
        File.Delete(Path.Combine(_repo.RepositoryPath, "gone.txt"));
        _repo.Commit("Delete a file", "Commit of the branch.");

        var diff = ReadDiff("gone.txt");

        Assert.Equal([new DiffLine(DiffLineKind.Deletion, 1, null, "g", false)], Lines(diff));
    }

    // Git prints a type change as two sections: the deletion of the file, then the addition of the link,
    // whose content is its target without a final line feed. Staged in the index so that the test needs
    // no symbolic link support from the file system.
    [Fact]
    public void AFileBecomingASymbolicLinkHasTwoSections()
    {
        var target = _repo.Git.RunWithInput("kept.txt", "hash-object", "-w", "--stdin").Trim();
        _repo.Git.Run("update-index", "--cacheinfo", $"120000,{target},gone.txt");
        _repo.Git.Run("commit", "--message", "Turn a file into a link", "--message", "Commit of the branch.");

        var diff = ReadDiff("gone.txt");

        Assert.Equal(2, diff.Hunks.Count);
        Assert.Equal([new DiffLine(DiffLineKind.Deletion, 1, null, "g", false), new DiffLine(DiffLineKind.Addition, null, 1, "kept.txt", true)], Lines(diff));
    }

    // --ignore-submodules=none overrides "ignore = all"; --submodule=short prints the commit as a line.
    [Fact]
    public void ASubmoduleHasItsCommitAsALine()
    {
        StageSubmodule();
        _repo.Git.Run("commit", "--message", "Add a submodule", "--message", "Commit of the branch.");

        var diff = ReadDiff("lib");

        Assert.Equal([new DiffLine(DiffLineKind.Addition, null, 1, $"Subproject commit {SubmoduleCommit}", false)], Lines(diff));
    }

    // The configuration of the reviewed repository cannot change the hunks of a file or of a submodule.
    [Theory]
    [InlineData("diff.context", "0")]
    [InlineData("diff.noprefix", "true")]
    [InlineData("diff.submodule", "log")]
    [InlineData("diff.submodule", "diff")]
    [InlineData("diff.renames", "copies")]
    public void RepositoryDiffSettingsDoNotChangeTheDiff(string name, string value)
    {
        _repo.WriteFile("kept.txt", "1\ntwo\n3\n");
        _repo.Git.Run("add", "kept.txt");
        StageSubmodule();
        _repo.Git.Run("commit", "--message", "Change a file and add a submodule", "--message", "Commit of the branch.");
        var expected = new[] { ReadDiff("kept.txt"), ReadDiff("lib") };

        _repo.Git.Run("config", name, value);
        var actual = new[] { ReadDiff("kept.txt"), ReadDiff("lib") };

        Assert.Equal(expected.SelectMany(diff => diff.Hunks).Select(hunk => hunk.Header), actual.SelectMany(diff => diff.Hunks).Select(hunk => hunk.Header));
        Assert.Equal(expected.SelectMany(Lines), actual.SelectMany(Lines));
        // Both reads would agree if they ignored --unified=3 alike: the context lines must be there.
        Assert.Equal(4, Lines(actual[0]).Count());
    }
}
