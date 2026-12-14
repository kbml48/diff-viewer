using Diffview.Analyses.FlaggedFiles;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Tests.Analyses.FlaggedFiles;

public sealed class FlaggedFilesAnalysisTests
{
    private static ChangedFile File(
        string path, string? oldPath = null, bool isBinary = false, long? size = 10, ChangeStatus? status = null) =>
        new(path, oldPath, status ?? (oldPath is null ? ChangeStatus.Modified : ChangeStatus.Renamed), 1, 1, isBinary, size);

    private static (FlagKind, string)? Classify(ChangedFile file) =>
        FileFlags.Classify(file) is { } flag ? (flag.Kind, flag.Category) : null;

    [Theory]
    [InlineData(".diffview.yml", "diffview configuration")]
    [InlineData("AGENTS.md", "agent instructions")]
    [InlineData("docs/CLAUDE.md", "agent instructions")]
    [InlineData(".opencode/commands/task.md", "agent instructions")]
    [InlineData(".claude/settings.json", "agent instructions")]
    [InlineData(".github/workflows/ci.yml", "CI/CD")]
    [InlineData(".gitlab-ci.yml", "CI/CD")]
    [InlineData(".circleci/config.yml", "CI/CD")]
    [InlineData(".github/actions/setup/action.yml", "CI/CD")]
    [InlineData(".gitlab/ci/test.yml", "CI/CD")]
    [InlineData("Jenkinsfile", "CI/CD")]
    [InlineData(".husky/pre-commit", "Git hooks")]
    [InlineData(".githooks/commit-msg", "Git hooks")]
    [InlineData("lefthook.yml", "Git hooks")]
    [InlineData(".env", "secrets")]
    [InlineData("config/.env.production", "secrets")]
    [InlineData("certs/server.pem", "secrets")]
    [InlineData("tls.key", "secrets")]
    [InlineData("home/.ssh/id_ed25519", "secrets")]
    public void ControlFiles(string path, string category) =>
        Assert.Equal((FlagKind.Control, category), Classify(File(path)));

    [Theory]
    [InlineData("web/package.json", "dependencies")]
    [InlineData("web/package-lock.json", "dependencies")]
    [InlineData("src/Diffview/Diffview.csproj", "dependencies")]
    [InlineData("requirements-dev.txt", "dependencies")]
    [InlineData("go.mod", "dependencies")]
    [InlineData(".gitmodules", "dependencies")]
    [InlineData("Dockerfile", "containers and infrastructure")]
    [InlineData("api/Dockerfile.dev", "containers and infrastructure")]
    [InlineData("docker-compose.override.yml", "containers and infrastructure")]
    [InlineData("infra/main.tf", "containers and infrastructure")]
    [InlineData("deploy/network.tf", "containers and infrastructure")]
    [InlineData("Makefile", "build scripts")]
    [InlineData("scripts/check", "build scripts")]
    [InlineData("web/scripts/build.mjs", "build scripts")]
    public void CriticalPoints(string path, string category) =>
        Assert.Equal((FlagKind.CriticalPoint, category), Classify(File(path)));

    [Theory]
    [InlineData("src/Program.cs")]
    [InlineData("README.md")]
    [InlineData("docs/environment.md")]
    [InlineData("src/keyboard.ts")]
    [InlineData("myscripts/run.sh")]
    [InlineData("src/infrastructure.cs")]
    [InlineData(".github/dependabot.yml")]
    [InlineData("scripts")]
    public void OtherFilesAreNotFlagged(string path) => Assert.Null(Classify(File(path)));

    [Theory]
    [InlineData(".GITHUB/Workflows/CI.yml", "CI/CD")]
    [InlineData("agents.md", "agent instructions")]
    [InlineData("Secret.PEM", "secrets")]
    [InlineData("DOCKERFILE", "containers and infrastructure")]
    [InlineData("Scripts/Build.ps1", "build scripts")]
    public void ComparisonIgnoresCase(string path, string category) => Assert.Equal(category, FileFlags.Classify(File(path))?.Category);

    [Fact]
    public void AControlFileWinsOverACriticalPoint()
    {
        Assert.Equal((FlagKind.Control, "CI/CD"), Classify(File(".github/workflows/build.sh", isBinary: true, size: 5_000_000)));
        Assert.Equal((FlagKind.Control, "agent instructions"), Classify(File(".claude/scripts/hook.sh")));
    }

    [Fact]
    public void ARenameIsClassifiedByItsOldAndNewPaths()
    {
        Assert.Equal((FlagKind.Control, "secrets"), Classify(File("notes.txt", oldPath: ".env")));
        Assert.Equal((FlagKind.Control, "agent instructions"), Classify(File("AGENTS.md", oldPath: "Makefile")));
        Assert.Equal((FlagKind.Control, "Git hooks"), Classify(File("scripts/pre-commit", oldPath: ".githooks/pre-commit")));
        Assert.Equal((FlagKind.CriticalPoint, "build scripts"), Classify(File("tools/build.sh", oldPath: "scripts/build.sh")));
        Assert.Null(Classify(File("src/b.cs", oldPath: "src/a.cs")));
    }

    [Fact]
    public void BinaryAndLargeFilesAreCriticalPoints()
    {
        Assert.Equal((FlagKind.CriticalPoint, "binary"), Classify(File("assets/logo.png", isBinary: true)));
        Assert.Equal((FlagKind.CriticalPoint, "large file"), Classify(File("data.csv", size: FileFlags.LargeFileThreshold + 1)));
        Assert.Null(Classify(File("data.csv", size: FileFlags.LargeFileThreshold)));
    }

    [Fact]
    public void ASubmoduleIsADependency()
    {
        Assert.Equal((FlagKind.CriticalPoint, "dependencies"), Classify(File("vendor/lib", size: null)));
        Assert.Null(Classify(File("vendor/lib", size: null, status: ChangeStatus.Deleted)));
    }

    [Fact]
    public void ADeletedFileIsFlaggedByItsPathOnly()
    {
        Assert.Equal((FlagKind.Control, "secrets"), Classify(File(".env", size: null, status: ChangeStatus.Deleted)));
        Assert.Null(Classify(File("assets/logo.png", isBinary: true, size: null, status: ChangeStatus.Deleted)));
    }

    [Fact]
    public void OneFindingPerFlaggedFileWithItsPathAndCategory()
    {
        var review = new Review(
            new ReviewRange("feature", "b", "main", "a", "a", "/common"),
            [File("src/a.cs"), File(".diffview.yml"), File("tools/Makefile", oldPath: "Makefile")],
            [],
            new NoFiles());

        var result = new FlaggedFilesAnalysis().Run(review);

        Assert.Equal("flagged-files", result.Id);
        Assert.Equal(
            [
                new Finding(Severity.StrongWarning, "Control file (diffview configuration).", ".diffview.yml"),
                new Finding(Severity.Warning, "Critical point (build scripts), renamed from Makefile.", "tools/Makefile"),
            ],
            result.Findings);
        Assert.Null(result.Details);
    }

    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }
}
