using Diffview.Git;

namespace Diffview.Tests.Git;

// A real temporary Git repository for integration tests (AGENTS.md, "Testing strategy"),
// deleted on Dispose. It ignores the Git configuration of the machine (global and system files),
// so a developer's hooks, signing or default branch settings cannot change the results.
internal sealed class TestRepo : IDisposable
{
    private readonly string _root;
    private readonly Dictionary<string, string> _isolatedEnvironment;

    // The parent folder of every TestRepo, and of the other temporary folders of the tests.
    public static readonly string TestsRoot = Path.Combine(Path.GetTempPath(), "diffview-tests");

    public TestRepo()
    {
        _root = Path.Combine(TestsRoot, Guid.NewGuid().ToString("N"));
        RepositoryPath = Path.Combine(_root, "repo");
        Directory.CreateDirectory(RepositoryPath);
        var globalConfig = Path.Combine(_root, "gitconfig");
        File.WriteAllText(globalConfig, "");
        _isolatedEnvironment = new Dictionary<string, string>
        {
            ["GIT_CONFIG_GLOBAL"] = globalConfig,
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            // Git never looks for a repository above the test directory (e.g. a temp dir inside a clone).
            ["GIT_CEILING_DIRECTORIES"] = _root,
        };
        Git = GitAt(RepositoryPath);

        Git.Run("init", "--initial-branch=main");
        Git.Run("config", "user.name", "Test Author");
        Git.Run("config", "user.email", "author@example.com");
        Git.Run("config", "core.autocrlf", "false");
    }

    public string RepositoryPath { get; }

    public GitRunner Git { get; }

    // The variables that isolate Git from the machine configuration, for other processes running Git.
    public IReadOnlyDictionary<string, string> IsolatedEnvironment => _isolatedEnvironment;

    // A runner in another directory of this test (a worktree), with the same isolated configuration.
    public GitRunner GitAt(string directory) => new(directory, environment: _isolatedEnvironment);

    public void WriteFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(RepositoryPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    // Stages every change and commits it; returns the full sha of the new commit.
    public string Commit(string title, string body)
    {
        Git.Run("add", "--all");
        Git.Run("commit", "--message", title, "--message", body);
        return Git.Run("rev-parse", "HEAD").Trim();
    }

    // Writes a valid execution report for `sha` listing all six contract steps, in the Git common directory
    // shared by the worktrees; `steps` replaces that list (JSON objects, e.g. """{ "name": "test", "status": "ok" }""").
    public void WriteExecutionReport(string sha, params string[] steps)
    {
        string[] allSteps = ["format", "build", "static-analysis", "test", "security-scan", "code-review"];
        var stepsJson = steps.Length > 0 ? steps : allSteps.Select(name => $$"""{ "name": "{{name}}", "status": "ok" }""").ToArray();
        var commonDir = Git.Run("rev-parse", "--path-format=absolute", "--git-common-dir").Trim();
        Directory.CreateDirectory(Path.Combine(commonDir, "diffview"));
        File.WriteAllText(
            Path.Combine(commonDir, "diffview", $"{sha}.json"),
            $$"""{ "diffview": 1, "sha": "{{sha}}", "base": "main", "agent": "test", "steps": [{{string.Join(", ", stepsJson)}}] }""");
    }

    // Creates the branch from HEAD and checks it out.
    public void CreateBranch(string name) => Git.Run("switch", "--create", name);

    // Creates the branch from HEAD in a new worktree, outside the repository; returns its path.
    public string AddWorktree(string branch)
    {
        var worktreePath = Path.Combine(_root, "worktrees", branch);
        Git.Run("worktree", "add", "-b", branch, worktreePath);
        return worktreePath;
    }

    // Creates an empty directory of this test that is not inside any Git repository; returns its path.
    public string CreateDirectoryOutsideRepository()
    {
        var path = Path.Combine(_root, "outside");
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        // Git writes its objects read-only, which Directory.Delete refuses on Windows.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Directory.Delete(_root, recursive: true);
    }
}
