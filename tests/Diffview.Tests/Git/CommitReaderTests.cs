using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class CommitReaderTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public CommitReaderTests()
    {
        _repo.WriteFile("base.txt", "1\n2\n3\n4\n5\n6\n7\n8\n");
        _repo.Commit("Add the base file", "Commit of main.");
        _repo.CreateBranch("feature");
    }

    public void Dispose() => _repo.Dispose();

    private IReadOnlyList<Commit> Read() =>
        CommitReader.Read(_repo.Git, ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null));

    [Fact]
    public void ListsTheCommitsOfTheBranchOldestFirstWithTheirFiles()
    {
        _repo.WriteFile("a.txt", "a\nb\n");
        var first = _repo.Commit("feat: add the first file", "First body.");
        _repo.WriteFile("a.txt", "c\n");
        _repo.WriteFile("b.txt", "d\n");
        var second = _repo.Commit("feat: change the first file", "Second body.");

        var commits = Read();

        Assert.Equal([first, second], commits.Select(commit => commit.Sha));
        Assert.Equal(
            ("feat: add the first file", "First body."), (commits[0].Title, commits[0].Body));
        Assert.Equal([new CommitFile("a.txt", 2, 0)], commits[0].Files);
        Assert.Equal([new CommitFile("a.txt", 1, 2), new CommitFile("b.txt", 1, 0)], commits[1].Files);
    }

    [Fact]
    public void CommitWithoutBodyHasAnEmptyBodyAndNoTrailer()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Git.Run("add", "--all");
        _repo.Git.Run("commit", "--message", "feat: add a file without body");

        var commit = Assert.Single(Read());

        Assert.Equal(("feat: add a file without body", "", 0), (commit.Title, commit.Body, commit.Trailers.Count));
    }

    [Fact]
    public void TrailersAreSeparatedFromTheBodyInOrderWithRepeatedKeysAndFoldedValues()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit(
            "feat: add a risky file",
            "Why this change.\n\nSecond paragraph, Risk: not a trailer.\n\n"
            + "Risk: a.txt first risk\nCo-authored-by: Someone <someone@example.com>\n"
            + "Risk: a.txt second risk\n  folded on two lines");

        var commit = Assert.Single(Read());

        Assert.Equal("Why this change.\n\nSecond paragraph, Risk: not a trailer.", commit.Body);
        Assert.Equal(
            [
                new Trailer("Risk", "a.txt first risk"),
                new Trailer("Co-authored-by", "Someone <someone@example.com>"),
                new Trailer("Risk", "a.txt second risk folded on two lines"),
            ],
            commit.Trailers);
    }

    [Fact]
    public void LastParagraphWithoutTrailersStaysInTheBody()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit("feat: add a file", "Why.\n\nRisk: a.txt mixed\nwith a line that is not a trailer");

        var commit = Assert.Single(Read());

        Assert.Equal("Why.\n\nRisk: a.txt mixed\nwith a line that is not a trailer", commit.Body);
        Assert.Empty(commit.Trailers);
    }

    [Fact]
    public void MixedLastParagraphWithAGitTrailerIsATrailerBlockAsForGit()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit("feat: add a file", "    Indented first line.\n\nnot a trailer\nSigned-off-by: Someone <s@example.com>");

        var commit = Assert.Single(Read());

        Assert.Equal("    Indented first line.", commit.Body);
        Assert.Equal([new Trailer("Signed-off-by", "Someone <s@example.com>")], commit.Trailers);
    }

    [Fact]
    public void MergeCommitsAreExcludedAndMergedCommitsKept()
    {
        _repo.WriteFile("a.txt", "a\n");
        var onFeature = _repo.Commit("feat: add a file", "On feature.");
        _repo.Git.Run("switch", "main");
        _repo.WriteFile("main.txt", "m\n");
        _repo.Commit("feat: change main", "On main.");
        _repo.CreateBranch("side");
        _repo.WriteFile("side.txt", "s\n");
        var onSide = _repo.Commit("feat: add a side file", "On side.");
        _repo.Git.Run("switch", "feature");
        _repo.Git.Run("merge", "--no-ff", "--no-edit", "side");

        var commits = Read();

        // main's commit is reachable from main, so it is outside the range even though side merged it.
        Assert.Equal([onFeature, onSide], commits.Select(commit => commit.Sha));
    }

    [Fact]
    public void RenamedFileHasItsNewPath()
    {
        _repo.Git.Run("mv", "base.txt", "renamed.txt");
        _repo.Commit("refactor: rename the base file", "Clearer name.");

        var commit = Assert.Single(Read());

        Assert.Equal([new CommitFile("renamed.txt", 0, 0)], commit.Files);
    }

    [Fact]
    public void RenameWithChangesToAnExoticPathCountsTheChangedLines()
    {
        const string Exotic = "dossier é/renommé 'cité' ✓.txt";
        Directory.CreateDirectory(Path.Combine(_repo.RepositoryPath, "dossier é"));
        _repo.Git.Run("mv", "base.txt", Exotic);
        File.AppendAllText(Path.Combine(_repo.RepositoryPath, Exotic), "9\n");
        _repo.Commit("refactor: rename and extend the base file", "Clearer name.");

        var commit = Assert.Single(Read());

        Assert.Equal([new CommitFile(Exotic, 1, 0)], commit.Files);
    }

    [Fact]
    public void EmptyCommitAndBinaryFileAreRead()
    {
        _repo.Git.Run("commit", "--allow-empty", "--message", "chore: mark a point", "--message", "Empty.");
        File.WriteAllBytes(Path.Combine(_repo.RepositoryPath, "image.bin"), [0, 1, 2, 0, 3]);
        _repo.Commit("feat: add an image", "Binary.");

        var commits = Read();

        Assert.Equal([[], [new CommitFile("image.bin", 0, 0)]], commits.Select(commit => commit.Files));
    }

    [Fact]
    public void BranchWithoutCommitsHasNoCommit() => Assert.Empty(Read());
}
