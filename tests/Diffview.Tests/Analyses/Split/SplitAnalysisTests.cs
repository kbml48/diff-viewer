using Diffview.Analyses.Split;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Tests.Analyses.Split;

public class SplitAnalysisTests
{
    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private static ChangedFile File(string path, int additions, int deletions = 0, string? oldPath = null) =>
        new(path, oldPath, oldPath is null ? ChangeStatus.Modified : ChangeStatus.Renamed, additions, deletions,
            IsBinary: false, NewBlobSize: 1);

    private static Commit CommitOf(string sha, params ChangedFile[] files) =>
        new(sha, $"feat: change {sha}", "body", [],
            [.. files.Select(file => new CommitFile(file.Path, file.Additions, file.Deletions))]);

    private static AnalysisResult Run(IReadOnlyList<ChangedFile> files, params Commit[] commits)
    {
        var review = new Review(new ReviewRange("feature", "b", "main", "a", "a", "/common"), files, commits, new NoFiles());
        var result = new SplitAnalysis().Run(review);
        Assert.Equal("split", result.Id);
        return result;
    }

    [Fact]
    public void AComfortableBranchGetsNoSuggestion()
    {
        var file = File("src/a.cs", 200);

        var result = Run([file], CommitOf("1111111", file), CommitOf("2222222"));

        Assert.Empty(result.Findings);
        Assert.Null(result.Details);
    }

    [Theory]
    [InlineData(201)]
    [InlineData(401)]
    public void ADifficultOrTooLargeBranchGetsAnInfoFindingWithItsSuggestions(int volume)
    {
        var file = File("src/a.cs", volume);

        var result = Run([file], CommitOf("1111111", file), CommitOf("2222222"));

        Assert.Equal(Severity.Info, Assert.Single(result.Findings).Severity);
        Assert.IsType<SplitDetails>(result.Details);
    }

    [Fact]
    public void EachCommitGetsItsVolumeWithoutLockfilesOldestFirst()
    {
        var code = File("src/a.cs", 150, 50);
        var lockfile = File("web/package-lock.json", 900);
        var docs = File("docs/guide.md", 30);

        var result = Run([code, lockfile, docs],
            CommitOf("aaaaaaa1234", code, lockfile), CommitOf("bbbbbbb5678", docs));

        var details = Assert.IsType<SplitDetails>(result.Details);
        Assert.Equal(
            [new CommitVolume("aaaaaaa1234", "feat: change aaaaaaa1234", 200), new CommitVolume("bbbbbbb5678", "feat: change bbbbbbb5678", 30)],
            details.ByCommit);
        Assert.Equal(
            "Split suggestion: by commit (aaaaaaa 200, bbbbbbb 30) or by top-level folder (src 200, docs 30), in changed lines.",
            Assert.Single(result.Findings).Message);
    }

    [Fact]
    public void ASingleCommitGetsNoSuggestionByCommit()
    {
        var file = File("src/a.cs", 300);

        var result = Run([file], CommitOf("1111111", file));

        var details = Assert.IsType<SplitDetails>(result.Details);
        Assert.Empty(details.ByCommit);
        Assert.Equal("Split suggestion: by top-level folder (src 300), in changed lines.", Assert.Single(result.Findings).Message);
    }

    [Fact]
    public void FoldersGoFromTheLargestToTheSmallestAndSkipThoseWithoutCountedLines()
    {
        var result = Run(
        [
            File("tests/a.cs", 50),
            File("src/a.cs", 100),
            File("src/b/c.cs", 60, 40),
            File("README.md", 50),
            File("web/package-lock.json", 900),
            File("lib/new.cs", 0, oldPath: "old/new.cs"),
            File("app/moved.cs", 5, 5, oldPath: "legacy/moved.cs"),
        ]);

        var details = Assert.IsType<SplitDetails>(result.Details);
        Assert.Equal(
            [new FolderVolume("src", 200), new FolderVolume(".", 50), new FolderVolume("tests", 50), new FolderVolume("app", 10)],
            details.ByFolder);
    }
}
