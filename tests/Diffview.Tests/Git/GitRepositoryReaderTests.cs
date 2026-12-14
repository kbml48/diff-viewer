using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class GitRepositoryReaderTests : IDisposable
{
    private readonly TestRepo _repo = new();
    private readonly string _commonDir;
    private readonly GitRepositoryReader _reader;

    public GitRepositoryReaderTests()
    {
        _commonDir = Path.GetFullPath(_repo.Git.Run("rev-parse", "--path-format=absolute", "--git-common-dir").Trim());
        _reader = new GitRepositoryReader(_repo.Git, _commonDir);
    }

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void ReadsAFileAsItIsInTheCommitNotInTheWorkingTree()
    {
        _repo.WriteFile("dir/my file.yml", "version: 1\n\n");
        _repo.WriteFile("empty.txt", "");
        var sha = _repo.Commit("Add files", "Body.");
        _repo.WriteFile("dir/my file.yml", "changed\n");

        Assert.Equal("version: 1\n\n", _reader.ReadFileAt(sha, "dir/my file.yml"));
        Assert.Equal("", _reader.ReadFileAt(sha, "empty.txt"));
    }

    [Fact]
    public void ReturnsNullForAMissingFileOrADirectory()
    {
        _repo.WriteFile("dir/a.txt", "a\n");
        var sha = _repo.Commit("Add a file", "Body.");

        Assert.Null(_reader.ReadFileAt(sha, ".diffview.yml"));
        Assert.Null(_reader.ReadFileAt(sha, "dir"));
        Assert.Null(_reader.ReadFileAt(sha, "dir/missing file.yml"));
    }

    [Fact]
    public void ReadsAFileUnderTheCommonDirOrReturnsNull()
    {
        Directory.CreateDirectory(Path.Combine(_commonDir, "diffview"));
        File.WriteAllText(Path.Combine(_commonDir, "diffview", "abc.json"), "{}");

        Assert.Equal("{}", _reader.ReadCommonDirFile("diffview/abc.json"));
        Assert.Null(_reader.ReadCommonDirFile("diffview/missing.json"));
    }

    [Theory]
    [InlineData("../outside.json")]
    [InlineData("diffview/../../outside.json")]
    [InlineData("/outside.json")]
    public void RefusesAPathOutsideTheCommonDir(string relativePath) =>
        Assert.Throws<ArgumentException>(() => _reader.ReadCommonDirFile(relativePath));
}
