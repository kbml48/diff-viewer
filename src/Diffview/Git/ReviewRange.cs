namespace Diffview.Git;

// What a command reviews (SPEC-V1.md, "Source du diff" and "Branche de base"): the commits of a branch
// since its merge-base with the base. Resolved once, then shared by every command.
// Branch is "HEAD" when the reviewed HEAD is detached. BaseName is the name shown to the user
// (and written in the execution report); every sha is a full commit sha.
// GitCommonDir is absolute and shared by all the worktrees of a repository (execution reports live there).
internal sealed record ReviewRange(
    string Branch,
    string BranchSha,
    string BaseName,
    string BaseSha,
    string MergeBase,
    string GitCommonDir)
{
    // Also the name of a range resolved from an explicit "HEAD" argument: callers cannot tell them apart.
    public const string DetachedHead = "HEAD";

    // Bases tried in this order when --base is not given. Fully qualified, so that a tag or a
    // branch named like another candidate cannot be picked instead: no silent guess.
    private static readonly string[] _defaultBases =
        ["refs/remotes/origin/HEAD", "refs/heads/main", "refs/heads/master"];

    // branch: the branch to review (null: the current branch, or the detached HEAD). Any revision
    // Git resolves to a commit is accepted (a tag, a sha) and shown as given.
    // baseRef: the --base option (null: the first existing default base).
    // Throws ReviewRangeException for anything that prevents computing the range.
    public static ReviewRange Resolve(GitRunner git, string? branch, string? baseRef)
    {
        try
        {
            var gitCommonDir = ResolveGitCommonDir(git);
            var (branchName, branchSha) = ResolveBranch(git, branch);
            var (baseName, baseSha) = ResolveBase(git, baseRef);
            var mergeBase = TryRun(git, "merge-base", baseSha, branchSha)
                ?? throw new ReviewRangeException(
                    $"'{branchName}' and the base '{baseName}' have no common commit: choose another base with --base.");
            return new ReviewRange(branchName, branchSha, baseName, baseSha, mergeBase, gitCommonDir);
        }
        catch (Exception exception) when (exception is GitNotFoundException or DirectoryNotFoundException)
        {
            throw new ReviewRangeException(exception.Message, exception);
        }
    }

    private static string ResolveGitCommonDir(GitRunner git)
    {
        string output;
        try
        {
            output = git.Run("rev-parse", "--path-format=absolute", "--git-common-dir").Trim();
        }
        catch (GitCommandException exception)
        {
            // Git's own message tells the cause: not a repository, dubious ownership, corruption…
            throw new ReviewRangeException(
                $"Cannot use {git.WorkingDirectory} as a Git repository: {exception.StandardError.Trim()}", exception);
        }
        // Git < 2.31 echoes the unknown --path-format option instead of rejecting it.
        if (output.Contains('\n', StringComparison.Ordinal) || !Path.IsPathFullyQualified(output))
        {
            throw new ReviewRangeException("diffview requires Git 2.31 or later: update Git.");
        }
        // GetFullPath turns the forward slashes Git prints on Windows into native separators.
        return Path.GetFullPath(output);
    }

    private static (string Name, string Sha) ResolveBranch(GitRunner git, string? branch)
    {
        if (branch is not null)
        {
            var sha = ResolveCommit(git, branch)
                ?? throw new ReviewRangeException($"Unknown branch '{branch}'.");
            return (branch, sha);
        }
        // symbolic-ref fails on a detached HEAD, which is reviewed as is.
        var current = TryRun(git, "symbolic-ref", "--quiet", "--short", "HEAD") ?? DetachedHead;
        var headSha = ResolveCommit(git, "HEAD")
            ?? throw new ReviewRangeException($"The current branch '{current}' has no commit yet.");
        return (current, headSha);
    }

    private static (string Name, string Sha) ResolveBase(GitRunner git, string? baseRef)
    {
        if (baseRef is not null)
        {
            var sha = ResolveCommit(git, baseRef)
                ?? throw new ReviewRangeException($"The base '{baseRef}' given with --base does not exist.");
            return (baseRef, sha);
        }
        foreach (var candidate in _defaultBases)
        {
            if (ResolveCommit(git, candidate) is { } sha)
            {
                return (DisplayName(git, candidate), sha);
            }
        }
        throw new ReviewRangeException(
            "No base branch found (tried origin/HEAD, main and master): give one with --base <ref>.");
    }

    // origin/HEAD is shown as the branch it points to (e.g. origin/main), which tells more.
    // fullRef is one of _defaultBases, never user input: no --end-of-options needed (rev-parse
    // only honors it with --verify).
    private static string DisplayName(GitRunner git, string fullRef) =>
        TryRun(git, "symbolic-ref", "--quiet", "--short", fullRef)
            ?? TryRun(git, "rev-parse", "--abbrev-ref", fullRef)
            ?? fullRef;

    // --end-of-options: a user-provided name starting with '-' is never read as an option.
    private static string? ResolveCommit(GitRunner git, string reference) =>
        TryRun(git, "rev-parse", "--verify", "--quiet", "--end-of-options", reference + "^{commit}");

    // The trimmed output, or null when Git answers "not found" with exit code 1 (rev-parse --verify
    // --quiet on a missing ref, symbolic-ref --quiet on a non-symbolic ref, merge-base without a
    // common commit). Any other failure is unexpected and reported with Git's message.
    private static string? TryRun(GitRunner git, string subcommand, params string[] arguments)
    {
        try
        {
            var output = git.Run(subcommand, arguments).Trim();
            return output.Length == 0 ? null : output;
        }
        catch (GitCommandException exception) when (exception.ExitCode == 1)
        {
            return null;
        }
        catch (GitCommandException exception)
        {
            throw new ReviewRangeException(exception.Message, exception);
        }
    }
}

// Why the review range cannot be computed, in a message meant for the user. Commands report it
// with the exit code ExitCodes.UsageError.
internal sealed class ReviewRangeException(string message, Exception? innerException = null)
    : Exception(message, innerException);
