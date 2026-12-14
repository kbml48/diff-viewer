namespace Diffview.Tests;

// Unit tests of the text logic; InitCommandTests cover the files on disk end to end.
public sealed class AgentFilesTests
{
    private const string Section = "<!-- diffview:contract:begin v1 -->\nnew\n<!-- diffview:contract:end -->\n";

    [Fact]
    public void TreatsAMarkerWithoutASpaceBeforeItsSuffixAsText()
    {
        const string Agents = "<!-- diffview:contract:begin-x -->\n";

        Assert.Equal(Agents + "\n" + Section, AgentFiles.WriteContract(Agents, Section));
    }

    [Fact]
    public void ReplacesASectionThatEndsTheFileWithoutANewline()
    {
        const string Agents = "# A\n<!-- diffview:contract:begin -->\nold\n<!-- diffview:contract:end -->";

        Assert.Equal("# A\n" + Section.TrimEnd('\n'), AgentFiles.WriteContract(Agents, Section));
    }

    [Theory]
    [InlineData("", "@AGENTS.md\n")]
    [InlineData("Rules are in AGENTS.md too.", "Rules are in AGENTS.md too.")]
    [InlineData("# Claude", "# Claude\n\n@AGENTS.md\n")]
    public void AddsTheReferenceOnlyWhenAgentsIsNotMentioned(string claude, string expected) =>
        Assert.Equal(expected, AgentFiles.WriteClaudeReference(claude));
}
