using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class GitRunnerTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void RunReturnsTheUtf8OutputOfACommit()
    {
        _repo.WriteFile("readme.md", "hello");
        var sha = _repo.Commit("Add the café readme", "Body with ünïcødé ✓.");

        var output = _repo.Git.Run("log", "-1", "--format=%s%n%b", sha);

        Assert.Equal("Add the café readme\nBody with ünïcødé ✓.\n\n", output);
    }

    [Fact]
    public void RunPassesArgumentsWithoutAShell()
    {
        // A shell would split on the spaces and expand the quote, the semicolon and the variable.
        const string FileName = "a file; echo 'x' $HOME.txt";
        _repo.WriteFile(FileName, "content");
        _repo.Commit("Add a file with an odd name", "Shell metacharacters in the name.");

        var output = _repo.Git.Run("ls-files", "--", FileName);

        Assert.Equal(FileName + "\n", output);
    }

    [Fact]
    public void RunNullSeparatedSplitsTheRecordsOfAZCommand()
    {
        _repo.WriteFile("one.txt", "1");
        _repo.WriteFile("dir/café.txt", "2");
        _repo.Commit("Add two files", "Without -z, Git quotes the non-ASCII name.");

        var files = _repo.Git.RunNullSeparated("ls-files", "-z");

        Assert.Equal(["dir/café.txt", "one.txt"], files);
    }

    [Fact]
    public void RunNullSeparatedReturnsNoRecordForAnEmptyOutput()
    {
        Assert.Empty(_repo.Git.RunNullSeparated("ls-files", "-z"));
    }

    [Fact]
    public void FailingCommandThrowsWithTheCommandAndStandardError()
    {
        var exception = Assert.Throws<GitCommandException>(() => _repo.Git.Run("rev-parse", "--verify", "nope"));

        Assert.Equal("git rev-parse --verify nope", exception.Command);
        Assert.Equal(128, exception.ExitCode);
        Assert.Contains("fatal", exception.StandardError, StringComparison.Ordinal);
        Assert.Contains("git rev-parse --verify nope", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingGitExecutableThrowsAnExplicitError()
    {
        var runner = new GitRunner(_repo.RepositoryPath, gitExecutable: "git-executable-that-does-not-exist");

        var exception = Assert.Throws<GitNotFoundException>(() => runner.Run("status"));

        Assert.Contains("install Git", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DiffDoesNotRunTheExternalDriverOrTextconvConfiguredInTheRepository()
    {
        // Each command creates the marker file if Git ever runs it (via sh, also with Git for Windows).
        var marker = Path.Combine(_repo.RepositoryPath, "..", "driver-ran").Replace('\\', '/');
        _repo.Git.Run("config", "diff.external", $"touch '{marker}'");
        _repo.Git.Run("config", "diff.spy.command", $"touch '{marker}'");
        _repo.Git.Run("config", "diff.spy.textconv", $"touch '{marker}' && cat");
        _repo.WriteFile(".gitattributes", "*.txt diff=spy\n");
        _repo.WriteFile("file.txt", "before\n");
        _repo.Commit("Add the file", "First version.");
        _repo.WriteFile("file.txt", "after\n");
        _repo.Commit("Change the file", "Second version.");

        var diff = _repo.Git.Run("diff", "HEAD~1", "HEAD");
        _repo.Git.Run("show", "HEAD");
        _repo.Git.Run("log", "-p");

        Assert.Contains("+after", diff, StringComparison.Ordinal);
        Assert.False(File.Exists(marker), "a diff driver from the repository configuration was run");

        // Control: the test setup does start the driver when asked to, so the assertion above is meaningful.
        _repo.Git.Run("diff", "--ext-diff", "HEAD~1", "HEAD");
        Assert.True(File.Exists(marker));
    }

    [Fact]
    public void TestRepoCreatesBranchesAndWorktrees()
    {
        _repo.WriteFile("file.txt", "content");
        var sha = _repo.Commit("Add the file", "Base commit.");

        _repo.CreateBranch("feature/x");
        var worktree = _repo.AddWorktree("other");

        Assert.Equal("feature/x\n", _repo.Git.Run("branch", "--show-current"));
        var worktreeGit = new GitRunner(worktree);
        Assert.Equal("other\n", worktreeGit.Run("branch", "--show-current"));
        Assert.Equal(sha + "\n", worktreeGit.Run("rev-parse", "HEAD"));
    }
}
