using Diffview.Analyses.FlaggedFilesCited;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Tests.Analyses.FlaggedFilesCited;

public sealed class FlaggedFilesCitedAnalysisTests
{
    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private static ChangedFile File(string path, string? oldPath = null) =>
        new(path, oldPath, oldPath is null ? ChangeStatus.Modified : ChangeStatus.Renamed, 1, 1, false, 10);

    private static Commit Commit(string body, params string[] touched) =>
        new("0123456789abcdef0123456789abcdef01234567", "feat: change the flagged file", body, [],
            touched.Select(path => new CommitFile(path, 1, 1)).ToList());

    private static AnalysisResult Run(IReadOnlyList<ChangedFile> files, params Commit[] commits) =>
        new FlaggedFilesCitedAnalysis().Run(new Review(
            new ReviewRange("feature", "b", "main", "a", "a", "/common"), files, commits, new NoFiles()));

    private static bool Cited(string path, string body) =>
        Run([File(path)], Commit(body, path)).Findings.Count == 0;

    [Theory]
    [InlineData("scripts/check", "Changes scripts/check to run the tests.")]
    [InlineData("scripts/check", "Changes `scripts/check`, which runs the steps.")]
    [InlineData("scripts/check", "(scripts/check): new step")]
    [InlineData(".github/workflows/ci.yml", "Risk: .github/workflows/ci.yml runs on every push")]
    [InlineData(".github/workflows/ci.yml", "Changes the workflows in .github/workflows/.")]
    [InlineData(".github/workflows/ci.yml", "Changes the workflows in .github/workflows")]
    [InlineData(".github/workflows/ci.yml", "Everything under .github is touched")]
    [InlineData("My App/My App.csproj", "Changes `My App/My App.csproj`.")]
    [InlineData("deploy/prod (old)/main.tf", "Changes deploy/prod (old) too")]
    [InlineData("scripts/check", "path=scripts/check|other")]
    public void ThePathOrAParentFolderIsACitation(string path, string body) => Assert.True(Cited(path, body));

    [Theory]
    [InlineData("scripts/check", "Changes scripts/check-commit-msg only.")]
    [InlineData("scripts/check", "Changes scripts/check.sh only.")]
    [InlineData("scripts/check", "Changes myscripts/check only.")]
    [InlineData("scripts/check", "Changes Scripts/Check only.")]
    [InlineData("web/package.json", "Changes package.json only.")]
    [InlineData(".github/workflows/ci.yml", "Changes the workflows only.")]
    public void ASubstringOrAnotherPathIsNotACitation(string path, string body) => Assert.False(Cited(path, body));

    [Fact]
    public void AnUncitedFlaggedFileIsAFailureWithItsPath()
    {
        var finding = Assert.Single(Run([File("Dockerfile")], Commit("Why the change is made.", "Dockerfile")).Findings);
        Assert.Equal(Severity.Failure, finding.Severity);
        Assert.Equal("Dockerfile", finding.Path);
        Assert.Contains("(0123456)", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTitleAndTheTrailersAreCitationsToo()
    {
        var commit = Commit("Why.", "Dockerfile", "AGENTS.md") with
        {
            Title = "build: update the Dockerfile image",
            Trailers = [new Trailer("Risk", "AGENTS.md changes the agent rules")],
        };
        Assert.Empty(Run([File("Dockerfile"), File("AGENTS.md")], commit).Findings);
    }

    [Fact]
    public void ACitationOnlyInACommitThatDoesNotTouchTheFileDoesNotCount()
    {
        var result = Run([File("Dockerfile")],
            Commit("Why the image changes.", "Dockerfile"),
            Commit("Explains the Dockerfile change.", "README.md"));
        Assert.Equal("Dockerfile", Assert.Single(result.Findings).Path);
    }

    [Fact]
    public void OneTouchingCommitThatCitesTheFileIsEnough()
    {
        var result = Run([File("Dockerfile")],
            Commit("Why the image changes.", "Dockerfile"),
            Commit("Pins the Dockerfile base image.", "Dockerfile"));
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void FilesThatAreNotFlaggedNeedNoCitation() =>
        Assert.Empty(Run([File("src/Program.cs")], Commit("Why.", "src/Program.cs")).Findings);

    [Fact]
    public void ARenamedFileIsCitedAndTouchedByItsOldOrNewPath()
    {
        Assert.Empty(Run([File("notes.txt", ".env")], Commit("Moves .env out of the way.", "notes.txt")).Findings);
        Assert.Empty(Run([File("notes.txt", ".env")], Commit("Writes notes.txt first.", ".env")).Findings);
        var finding = Assert.Single(Run([File("notes.txt", ".env")], Commit("Why.", "notes.txt")).Findings);
        Assert.Contains("renamed from .env", finding.Message, StringComparison.Ordinal);
    }
}
