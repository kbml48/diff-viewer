using Diffview.Analyses.Volume;
using Diffview.Git;
using Diffview.Model;

namespace Diffview.Tests.Analyses.Volume;

public class VolumeAnalysisTests
{
    private sealed class NoFiles : IRepositoryReader
    {
        public string? ReadFileAt(string sha, string path) => null;

        public string? ReadCommonDirFile(string relativePath) => null;
    }

    private static ChangedFile File(string path, int additions, int deletions = 0, string? oldPath = null) =>
        new(path, oldPath, oldPath is null ? ChangeStatus.Modified : ChangeStatus.Renamed, additions, deletions,
            IsBinary: false, NewBlobSize: 1);

    private static Commit CommitTitled(string title) => new("sha", title, "body", [], []);

    private static (Finding Finding, VolumeDetails Details) Run(
        IReadOnlyList<ChangedFile> files, params string[] commitTitles)
    {
        var review = new Review(
            new ReviewRange("feature", "b", "main", "a", "a", "/common"),
            files,
            [.. commitTitles.Select(CommitTitled)],
            new NoFiles());
        var result = new VolumeAnalysis().Run(review);
        Assert.Equal("volume", result.Id);
        return (Assert.Single(result.Findings), Assert.IsType<VolumeDetails>(result.Details));
    }

    [Theory]
    [InlineData(200, nameof(Severity.Info), nameof(VolumeBand.Green))]
    [InlineData(201, nameof(Severity.Warning), nameof(VolumeBand.Orange))]
    [InlineData(400, nameof(Severity.Warning), nameof(VolumeBand.Orange))]
    [InlineData(401, nameof(Severity.Failure), nameof(VolumeBand.Red))]
    public void TheBandAndItsSeverityChangeAfter200And400Lines(int volume, string severityName, string bandName)
    {
        // Internal enums cannot be parameters of a public test method: they are passed by name.
        var severity = Enum.Parse<Severity>(severityName);
        var band = Enum.Parse<VolumeBand>(bandName);

        var (finding, details) = Run([File("src/a.cs", volume - 1, 1)]);

        Assert.Equal(severity, finding.Severity);
        Assert.StartsWith($"{volume} changed lines", finding.Message);
        Assert.Equal(volume, details.Volume);
        Assert.Equal(band, details.Band);
    }

    [Fact]
    public void TheVolumeSumsAdditionsAndDeletionsExceptLockfilesPureRenamesAndBinaries()
    {
        var binary = new ChangedFile("logo.png", null, ChangeStatus.Added, 0, 0, IsBinary: true, NewBlobSize: 10);
        var (_, details) = Run(
        [
            File("src/a.cs", 10, 5),
            File("web/package-lock.json", 900, 300),
            File("src/new.cs", 0, oldPath: "src/old.cs"),
            binary,
        ]);

        Assert.Equal(15, details.Volume);
        Assert.Equal(4, details.FileCount);
    }

    [Fact]
    public void TopLevelFoldersAreDistinctSortedIncludeRenameSourcesAndUseADotForTheRoot()
    {
        var (_, details) = Run(
        [
            File("web/src/App.tsx", 1),
            File("README.md", 1),
            File("src/a.cs", 1),
            File("src/b/c.cs", 1),
            File("tests/x.cs", 0, oldPath: "old/x.cs"),
        ]);

        Assert.Equal([".", "old", "src", "tests", "web"], details.TopLevelFolders);
    }

    [Fact]
    public void CommitTypesAreTheDistinctTypesOfConventionalTitles()
    {
        var (_, details) = Run(
            [],
            "feat(api): add the orders pagination",
            "fix!: reject an empty page size",
            "Feat: document the page size",
            "a title without a type",
            "wip: not yet done");

        Assert.Equal(["feat", "fix", "wip"], details.CommitTypes);
    }

    [Theory]
    [InlineData(false, "feat: add a feature")]
    [InlineData(false, "feat: add a feature", "test: cover the feature", "docs: describe the feature")]
    [InlineData(true, "feat: add a feature", "refactor(core): extract a helper")]
    [InlineData(true, "fix: fix a bug", "chore: bump a tool", "test: cover the bug")]
    [InlineData(false, "feat: add a feature", "Feat: extend the feature")]
    [InlineData(true, "feat: add a feature", "wip: not yet done")]
    public void NaturesAreMixedWithTwoTypesOtherThanTestAndDocs(bool mixesNatures, params string[] titles)
    {
        var (finding, details) = Run([File("src/a.cs", 1)], titles);

        Assert.Equal(mixesNatures, details.MixesNatures);
        Assert.Equal(Severity.Info, finding.Severity);
    }

    [Fact]
    public void TheFindingSaysLineForASingleLine()
    {
        var (finding, _) = Run([File("src/a.cs", 1)]);

        Assert.Equal("1 changed line (lockfiles excluded): comfortable review (<= 200).", finding.Message);
    }
}
