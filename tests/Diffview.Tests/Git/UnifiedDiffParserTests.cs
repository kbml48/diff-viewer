using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class UnifiedDiffParserTests
{
    private static string Output(params string[] lines) => string.Concat(lines.Select(line => line + "\n"));

    [Fact]
    public void LinesAreNumberedOnTheirSidesAndHunksKeepTheirHeader()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "diff --git a/f.txt b/f.txt", "index 1111111..2222222 100644", "--- a/f.txt", "+++ b/f.txt",
            "@@ -1,3 +1,3 @@ class F", " one", "-two", "+TWO", " three",
            "@@ -10,2 +10,3 @@", " ten", "+new", " eleven"));

        Assert.False(diff.IsBinary);
        Assert.Equal(["@@ -1,3 +1,3 @@ class F", "@@ -10,2 +10,3 @@"], diff.Hunks.Select(hunk => hunk.Header));
        Assert.Equal(
            ["Context 1 1 one", "Deletion 2  two", "Addition  2 TWO", "Context 3 3 three", "Context 10 10 ten", "Addition  11 new", "Context 11 12 eleven"],
            diff.Hunks.SelectMany(hunk => hunk.Lines).Select(line => $"{line.Kind} {line.OldNumber} {line.NewNumber} {line.Text}"));
        Assert.DoesNotContain(diff.Hunks.SelectMany(hunk => hunk.Lines), line => line.NoNewlineAtEnd);
    }

    [Fact]
    public void TheNoNewlineMarkerFlagsTheLineBeforeIt()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "@@ -1 +1 @@", "-old", @"\ No newline at end of file", "+new", @"\ No newline at end of file"));

        Assert.Equal([new DiffLine(DiffLineKind.Deletion, 1, null, "old", true), new DiffLine(DiffLineKind.Addition, null, 1, "new", true)], diff.Hunks.Single().Lines);
    }

    // Counted from the hunk header, content lines that look like headers stay lines of the hunk.
    [Fact]
    public void ContentLinesThatLookLikeHeadersAreLines()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "@@ -1,2 +1,3 @@", "--- a/x", "-diff --git a/x b/x", "+++ b/x", "+@@ -1 +1 @@", "+Binary files a and b differ"));

        Assert.False(diff.IsBinary);
        Assert.Equal(
            ["-- a/x", "diff --git a/x b/x", "++ b/x", "@@ -1 +1 @@", "Binary files a and b differ"],
            diff.Hunks.Single().Lines.Select(line => line.Text));
    }

    [Fact]
    public void ABinaryFileHasNoHunks()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "diff --git a/i.png b/i.png", "index 1111111..2222222 100644", "Binary files a/i.png and b/i.png differ"));

        Assert.True(diff.IsBinary);
        Assert.Empty(diff.Hunks);
    }

    // Git prints a type change as a deletion followed by an addition of the same path.
    [Fact]
    public void TheHunksOfSeveralSectionsAreKeptInOrder()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "diff --git a/l b/l", "deleted file mode 100644", "--- a/l", "+++ /dev/null", "@@ -1 +0,0 @@", "-text",
            "diff --git a/l b/l", "new file mode 120000", "--- /dev/null", "+++ b/l", "@@ -0,0 +1 @@", "+target",
            @"\ No newline at end of file"));

        Assert.Equal(
            [new DiffLine(DiffLineKind.Deletion, 1, null, "text", false), new DiffLine(DiffLineKind.Addition, null, 1, "target", true)],
            diff.Hunks.SelectMany(hunk => hunk.Lines));
    }

    // The header lines of a rename with a mode change, and of an added file, are skipped.
    [Fact]
    public void FileHeaderLinesAreSkipped()
    {
        var diff = UnifiedDiffParser.Parse(Output(
            "diff --git a/old b/new", "old mode 100644", "new mode 100755", "similarity index 100%", "rename from old", "rename to new",
            "diff --git a/added b/added", "new file mode 100644", "index 0000000..1111111", "--- /dev/null", "+++ b/added",
            "diff --git a/gone b/gone", "deleted file mode 100644"));

        Assert.False(diff.IsBinary);
        Assert.Empty(diff.Hunks);
    }

    // An unknown line outside a hunk (FileDiffReader never asks for it) would otherwise hide a change.
    [Theory]
    [InlineData("diff --git a/i.png b/i.png\nGIT binary patch\nliteral 4\n")]
    [InlineData("Submodule lib 0000000...1111111 (new submodule)\n")]
    [InlineData("copy from a\n")]
    [InlineData("@@ -1 +1 @@\n-a\n+b\n+c\n")]
    [InlineData("@@ -1,2 +1,2 @@\n context\n")]
    [InlineData("@@ -1 +1 @@\n+new\n+extra\n")]
    [InlineData("@@ nonsense @@\n")]
    [InlineData("\\ No newline at end of file\n")]
    public void UnexpectedOutputThrows(string output) =>
        Assert.Throws<InvalidDataException>(() => UnifiedDiffParser.Parse(output));
}
