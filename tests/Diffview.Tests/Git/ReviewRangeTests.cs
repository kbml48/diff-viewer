using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class ReviewRangeTests : IDisposable
{
    private readonly TestRepo _repo = new();
    private readonly string _mainSha;

    public ReviewRangeTests()
    {
        _repo.WriteFile("file.txt", "base\n");
        _mainSha = _repo.Commit("Add the base file", "Commit of main.");
    }

    public void Dispose() => _repo.Dispose();

    // Creates `feature` from main with one commit, checked out; returns its sha.
    private string CommitOnFeature()
    {
        _repo.CreateBranch("feature");
        _repo.WriteFile("file.txt", "feature\n");
        return _repo.Commit("Change the file", "Commit of the feature.");
    }

    [Fact]
    public void ResolvesTheCurrentBranchAgainstMain()
    {
        var featureSha = CommitOnFeature();

        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);

        var gitDir = MainGitDir();
        Assert.Equal(new ReviewRange("feature", featureSha, "main", _mainSha, _mainSha, gitDir), range);
    }

    [Fact]
    public void ResolvesTheBranchGivenAsArgumentRatherThanTheCurrentOne()
    {
        var featureSha = CommitOnFeature();
        _repo.Git.Run("switch", "main");

        var range = ReviewRange.Resolve(_repo.Git, "feature", baseRef: null);

        Assert.Equal(("feature", featureSha), (range.Branch, range.BranchSha));
    }

    [Fact]
    public void ResolvesADetachedHead()
    {
        var featureSha = CommitOnFeature();
        _repo.Git.Run("switch", "--detach", "feature");

        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);

        Assert.Equal((ReviewRange.DetachedHead, featureSha, _mainSha), (range.Branch, range.BranchSha, range.MergeBase));
    }

    [Fact]
    public void MergeBaseIsTheForkPointWhenTheBaseMovedOn()
    {
        CommitOnFeature();
        _repo.Git.Run("switch", "main");
        _repo.WriteFile("other.txt", "later\n");
        var laterMainSha = _repo.Commit("Add another file", "Main moved on.");

        var range = ReviewRange.Resolve(_repo.Git, "feature", baseRef: null);

        Assert.Equal((laterMainSha, _mainSha), (range.BaseSha, range.MergeBase));
    }

    [Fact]
    public void BaseOptionWinsOverTheDefaultBases()
    {
        _repo.CreateBranch("develop");
        _repo.WriteFile("develop.txt", "develop\n");
        var developSha = _repo.Commit("Add a develop file", "Commit of develop.");
        var featureSha = CommitOnFeature();
        SetOriginHead(_mainSha);

        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: "develop");

        Assert.Equal(("develop", developSha, developSha, featureSha),
            (range.BaseName, range.BaseSha, range.MergeBase, range.BranchSha));
    }

    [Fact]
    public void UnknownBaseOptionIsAnError()
    {
        CommitOnFeature();

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, null, "nope"));

        Assert.Contains("'nope'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("--base", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OriginHeadWinsOverMainAndIsShownAsTheBranchItPointsTo()
    {
        CommitOnFeature();
        _repo.Git.Run("switch", "main");
        _repo.WriteFile("other.txt", "later\n");
        var laterMainSha = _repo.Commit("Add another file", "Local main is ahead of origin.");
        SetOriginHead(_mainSha);

        var range = ReviewRange.Resolve(_repo.Git, "feature", baseRef: null);

        Assert.Equal(("origin/main", _mainSha), (range.BaseName, range.BaseSha));
        Assert.NotEqual(laterMainSha, range.BaseSha);
    }

    [Fact]
    public void MasterIsTheBaseWhenThereIsNoMain()
    {
        _repo.Git.Run("branch", "--move", "main", "master");
        CommitOnFeature();

        var range = ReviewRange.Resolve(_repo.Git, branch: null, baseRef: null);

        Assert.Equal(("master", _mainSha), (range.BaseName, range.BaseSha));
    }

    [Fact]
    public void ADefaultBaseIsOnlyABranchNotATagOfTheSameName()
    {
        _repo.Git.Run("branch", "--move", "main", "trunk");
        _repo.Git.Run("tag", "main");
        CommitOnFeature();

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, null, null));

        Assert.Contains("No base branch found", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoDefaultBaseIsAnErrorAskingForBase()
    {
        _repo.Git.Run("branch", "--move", "main", "trunk");

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, null, null));

        Assert.Contains("--base <ref>", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownBranchIsAnError()
    {
        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, "nope", null));

        Assert.Contains("Unknown branch 'nope'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnexpectedGitFailureIsNotReportedAsAnUnknownBranch()
    {
        // Git fails with exit code 128, not 1, on a reflog entry that does not exist.
        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, "main@{99}", null));

        Assert.DoesNotContain("Unknown branch", exception.Message, StringComparison.Ordinal);
        Assert.Equal(128, Assert.IsType<GitCommandException>(exception.InnerException).ExitCode);
    }

    [Fact]
    public void BranchNameStartingWithADashIsNotReadAsAnOption()
    {
        var exception = Assert.Throws<ReviewRangeException>(
            () => ReviewRange.Resolve(_repo.Git, "--git-dir", null));

        Assert.Contains("Unknown branch '--git-dir'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BranchWithoutCommonHistoryIsAnError()
    {
        _repo.Git.Run("switch", "--orphan", "unrelated");
        _repo.WriteFile("file.txt", "unrelated\n");
        _repo.Commit("Start an unrelated history", "No common commit with main.");

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, null, null));

        Assert.Contains("'unrelated' and the base 'main' have no common commit", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BranchWithoutCommitIsAnError()
    {
        _repo.Git.Run("switch", "--orphan", "empty");

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(_repo.Git, null, null));

        Assert.Contains("'empty' has no commit", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OutsideAGitRepositoryIsAnError()
    {
        var git = _repo.GitAt(_repo.CreateDirectoryOutsideRepository());

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(git, null, null));

        Assert.Contains("not a git repository", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.IsType<GitCommandException>(exception.InnerException);
    }

    [Fact]
    public void MissingGitIsAnError()
    {
        var git = new GitRunner(_repo.RepositoryPath, gitExecutable: "git-executable-that-does-not-exist");

        var exception = Assert.Throws<ReviewRangeException>(() => ReviewRange.Resolve(git, null, null));

        Assert.IsType<GitNotFoundException>(exception.InnerException);
        Assert.Contains("install Git", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GitCommonDirIsTheMainRepositoryFromAWorktree()
    {
        var worktree = _repo.AddWorktree("feature");
        var worktreeGit = _repo.GitAt(worktree);
        File.WriteAllText(Path.Combine(worktree, "file.txt"), "worktree\n");
        worktreeGit.Run("commit", "--all", "--message", "Change in the worktree", "--message", "Body.");
        var featureSha = worktreeGit.Run("rev-parse", "HEAD").Trim();

        var range = ReviewRange.Resolve(worktreeGit, branch: null, baseRef: null);

        var gitDir = MainGitDir();
        Assert.Equal(new ReviewRange("feature", featureSha, "main", _mainSha, _mainSha, gitDir), range);
    }

    // The .git directory of the main repository, as Git sees it (Git may spell the temp path differently).
    private string MainGitDir() => Path.GetFullPath(_repo.Git.Run("rev-parse", "--absolute-git-dir").Trim());

    // Simulates a clone: origin/main at the given commit, and origin/HEAD pointing to it.
    private void SetOriginHead(string sha)
    {
        _repo.Git.Run("update-ref", "refs/remotes/origin/main", sha);
        _repo.Git.Run("symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/main");
    }
}
