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
    public void RunWithInputWritesTheInputToTheStandardInputOfGit()
    {
        _repo.WriteFile("café.txt", "1");
        _repo.Commit("Add a file", "Its path is read back from stdin.");

        var output = _repo.Git.RunWithInput("HEAD:café.txt\n", "cat-file", "--batch-check=%(objecttype) %(objectsize)");

        Assert.Equal("blob 1\n", output);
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
    public void MissingWorkingDirectoryIsNotReportedAsMissingGit()
    {
        var runner = new GitRunner(Path.Combine(_repo.RepositoryPath, "does-not-exist"));

        Assert.Throws<DirectoryNotFoundException>(() => runner.Run("status"));
    }

    [Fact]
    public void PatchCommandsDoNotRunTheExternalDriverOrTextconvConfiguredInTheRepository()
    {
        // Each command creates its marker file if Git ever runs it (via sh, also with Git for Windows).
        var driverMarker = MarkerPath("driver-ran");
        var textconvMarker = MarkerPath("textconv-ran");
        _repo.Git.Run("config", "diff.external", $"touch '{driverMarker}'");
        _repo.Git.Run("config", "diff.spy.command", $"touch '{driverMarker}'");
        _repo.Git.Run("config", "diff.spy.textconv", $"touch '{textconvMarker}' && cat");
        _repo.WriteFile(".gitattributes", "*.txt diff=spy\n");
        _repo.WriteFile("file.txt", "before\n");
        _repo.Commit("Add the file", "First version.");
        _repo.WriteFile("file.txt", "after\n");
        _repo.Commit("Change the file", "Second version.");

        Assert.Contains("+after", _repo.Git.Run("diff", "HEAD~1", "HEAD"), StringComparison.Ordinal);
        Assert.Contains("+after", _repo.Git.Run("show", "HEAD"), StringComparison.Ordinal);
        Assert.Contains("+after", _repo.Git.Run("log", "-p"), StringComparison.Ordinal);
        Assert.False(File.Exists(driverMarker), "an external diff driver from the repository was run");
        Assert.False(File.Exists(textconvMarker), "a textconv filter from the repository was run");

        // Controls: the setup does start each command when asked to, so the assertions above are meaningful.
        _repo.Git.Run("diff", "--textconv", "HEAD~1", "HEAD");
        Assert.True(File.Exists(textconvMarker));
        _repo.Git.Run("diff", "--ext-diff", "HEAD~1", "HEAD");
        Assert.True(File.Exists(driverMarker));
    }

    [Fact]
    public void LogDoesNotRunTheSignatureProgramConfiguredInTheRepository()
    {
        var marker = MarkerPath("gpg-ran");
        var spy = MarkerPath("spy-gpg");
        File.WriteAllText(spy, $"#!/bin/sh\ntouch '{marker}'\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(spy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        _repo.Git.Run("config", "gpg.program", spy);
        _repo.Git.Run("config", "log.showSignature", "true");
        _repo.WriteFile("file.txt", "content\n");
        _repo.Commit("Add the file", "Unsigned base commit.");
        // A commit carrying a (fake) signature: Git hands it to gpg.program for verification.
        var tree = _repo.Git.Run("rev-parse", "HEAD^{tree}").Trim();
        var signedCommit = MarkerPath("signed-commit");
        File.WriteAllText(signedCommit, $"tree {tree}\nauthor A <a@example.com> 0 +0000\n"
            + "committer A <a@example.com> 0 +0000\ngpgsig -----BEGIN PGP SIGNATURE-----\n \n"
            + " -----END PGP SIGNATURE-----\n\nSigned commit\n");
        var sha = _repo.Git.Run("hash-object", "-t", "commit", "-w", signedCommit).Trim();

        _repo.Git.Run("log", "-1", sha);
        _repo.Git.Run("show", sha);
        Assert.False(File.Exists(marker), "the signature program from the repository was run");

        // Control: the setup does start the program when asked to.
        _repo.Git.Run("log", "-1", "--show-signature", sha);
        Assert.True(File.Exists(marker));
    }

    // A path next to the repository (not inside it), with forward slashes so that sh accepts it on Windows.
    private string MarkerPath(string name) =>
        Path.GetFullPath(Path.Combine(_repo.RepositoryPath, "..", name)).Replace('\\', '/');

    [Fact]
    public void TestRepoCreatesBranchesAndWorktrees()
    {
        _repo.WriteFile("file.txt", "content");
        var sha = _repo.Commit("Add the file", "Base commit.");

        _repo.CreateBranch("feature/x");
        var worktree = _repo.AddWorktree("other");

        Assert.Equal("feature/x\n", _repo.Git.Run("branch", "--show-current"));
        var worktreeGit = _repo.GitAt(worktree);
        Assert.Equal("other\n", worktreeGit.Run("branch", "--show-current"));
        Assert.Equal(sha + "\n", worktreeGit.Run("rev-parse", "HEAD"));
    }
}
