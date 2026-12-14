using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class ChangedFileReaderTests : IDisposable
{
    private const string EightLines = "1\n2\n3\n4\n5\n6\n7\n8\n";
    private readonly TestRepo _repo = new();

    public ChangedFileReaderTests()
    {
        _repo.WriteFile("modified.txt", "one\n");
        _repo.WriteFile("deleted.txt", "gone\n");
        _repo.WriteFile("renamed.txt", EightLines);
        _repo.WriteFile("renamed-and-changed.txt", EightLines.Replace('1', 'a'));
        _repo.Commit("Add the base files", "Commit of main.");
        _repo.CreateBranch("feature");
    }

    public void Dispose() => _repo.Dispose();

    // Commits the changes on `feature`, then lists the changed files of its range against main.
    private IReadOnlyList<ChangedFile> CommitAndRead()
    {
        _repo.Commit("Change the files", "Commit of the feature.");
        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);
        return ChangedFileReader.Read(_repo.Git, range);
    }

    private void Move(string from, string to)
    {
        // git mv needs the target folder to exist.
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_repo.RepositoryPath, to))!);
        _repo.Git.Run("mv", from, to);
    }

    [Fact]
    public void ListsAddedModifiedAndDeletedFilesWithTheirLineCountsAndSizes()
    {
        _repo.WriteFile("added.txt", "a\nb\n");
        _repo.WriteFile("modified.txt", "two\nthree\n");
        File.Delete(Path.Combine(_repo.RepositoryPath, "deleted.txt"));

        var files = CommitAndRead();

        Assert.Equal(
            [
                new ChangedFile("added.txt", null, ChangeStatus.Added, 2, 0, false, 4),
                new ChangedFile("deleted.txt", null, ChangeStatus.Deleted, 0, 1, false, null),
                new ChangedFile("modified.txt", null, ChangeStatus.Modified, 2, 1, false, 10),
            ],
            files);
    }

    [Fact]
    public void PureRenameCountsNoLineAndKeepsTheOldPath()
    {
        Move("renamed.txt", "moved/renamed.txt");

        var file = Assert.Single(CommitAndRead());

        Assert.Equal(
            new ChangedFile("moved/renamed.txt", "renamed.txt", ChangeStatus.Renamed, 0, 0, false, 16), file);
    }

    [Fact]
    public void RenameWithChangesCountsTheChangedLines()
    {
        Move("renamed-and-changed.txt", "changed.txt");
        File.AppendAllText(Path.Combine(_repo.RepositoryPath, "changed.txt"), "9\n");

        var file = Assert.Single(CommitAndRead());

        Assert.Equal(
            new ChangedFile("changed.txt", "renamed-and-changed.txt", ChangeStatus.Renamed, 1, 0, false, 18), file);
    }

    [Fact]
    public void BinaryFileIsMarkedBinaryWithoutLines()
    {
        File.WriteAllBytes(Path.Combine(_repo.RepositoryPath, "image.bin"), [0, 1, 2, 0, 3]);

        var file = Assert.Single(CommitAndRead());

        Assert.Equal(new ChangedFile("image.bin", null, ChangeStatus.Added, 0, 0, true, 5), file);
    }

    [Fact]
    public void PathsWithSpacesAccentsAndSpecialCharactersAreReadAsIs()
    {
        // Without -z, Git would quote this path; it stays a valid file name on Windows (no tab, no '"').
        const string Exotic = "dossier é/un fichier 'cité' ; $HOME & ✓.txt";
        _repo.WriteFile(Exotic, "x\n");
        Move("renamed.txt", "renommé à côté.txt");

        var files = CommitAndRead();

        Assert.Equal(
            [
                (Exotic, (string?)null, ChangeStatus.Added),
                ("renommé à côté.txt", "renamed.txt", ChangeStatus.Renamed),
            ],
            files.Select(file => (file.Path, file.OldPath, file.Status)));
    }

    [Fact]
    public void LockfileInASubfolderIsRecognised()
    {
        _repo.WriteFile("web/app/package-lock.json", "{}\n");
        _repo.WriteFile("web/app/package.json", "{}\n");

        var files = CommitAndRead();

        Assert.Equal(
            [("web/app/package-lock.json", true), ("web/app/package.json", false)],
            files.Select(file => (file.Path, file.IsLockfile)));
    }

    [Fact]
    public void SubmoduleHasNoBlobSizeAndCountsItsSubprojectLine()
    {
        // A gitlink to a commit absent from the repository, as a submodule usually is, that the branch
        // asks Git to ignore. Committed without TestRepo.Commit, whose `add --all` would unstage it.
        _repo.WriteFile(".gitmodules", "[submodule \"lib\"]\n\tpath = lib\n\turl = ./lib\n\tignore = all\n");
        _repo.Git.Run("update-index", "--add", "--cacheinfo", "160000,1111111111111111111111111111111111111111,lib");
        _repo.Git.Run("add", ".gitmodules");
        _repo.Git.Run("commit", "--message", "Add a submodule", "--message", "Gitlink only.");
        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);

        var file = ChangedFileReader.Read(_repo.Git, range).Single(file => file.Path == "lib");

        Assert.Equal(new ChangedFile("lib", null, ChangeStatus.Added, 1, 0, false, null), file);
    }

    [Fact]
    public void BranchWithoutChangesHasNoFile()
    {
        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);

        Assert.Empty(ChangedFileReader.Read(_repo.Git, range));
    }
}
