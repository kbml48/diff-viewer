using System.Diagnostics;
using Diffview.Tests.Git;

namespace Diffview.Tests;

// End-to-end: runs the real diffview process, whose working directory decides the repository.
public sealed class InitCommandTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    // The test project copies templates/diffview.yml next to its binaries (Diffview.Tests.csproj).
    private static byte[] TemplateBytes => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "templates", "diffview.yml"));

    private string ConfigPath => Path.Combine(_repo.RepositoryPath, ".diffview.yml");

    [Fact]
    public void CreatesTheConfigurationFromTheTemplateAtTheRepositoryRoot()
    {
        var (exitCode, output, error) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(TemplateBytes, File.ReadAllBytes(ConfigPath));
        Assert.StartsWith("Created .diffview.yml", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Fact]
    public void CreatesTheConfigurationAtTheRootWhenRunFromASubdirectory()
    {
        var subdirectory = Path.Combine(_repo.RepositoryPath, "src", "nested");
        Directory.CreateDirectory(subdirectory);

        var (exitCode, _, _) = RunDiffview(subdirectory, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(TemplateBytes, File.ReadAllBytes(ConfigPath));
        Assert.False(File.Exists(Path.Combine(subdirectory, ".diffview.yml")));
    }

    [Fact]
    public void LeavesAnExistingConfigurationUnchanged()
    {
        const string Existing = "version: 1\nsteps:\n  build: make\n";
        _repo.WriteFile(".diffview.yml", Existing);

        var (exitCode, output, error) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(Existing, File.ReadAllText(ConfigPath));
        Assert.StartsWith(".diffview.yml already exists: left unchanged.", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    private static string Contract => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "templates", "agents-contract.md"));

    private byte[] ReadBytes(string name) => File.ReadAllBytes(Path.Combine(_repo.RepositoryPath, name));

    private string ReadText(string name) => File.ReadAllText(Path.Combine(_repo.RepositoryPath, name));

    [Fact]
    public void CreatesAgentsAndClaudeFilesWhenAbsent()
    {
        var (exitCode, output, error) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(Contract, ReadText("AGENTS.md"));
        Assert.Equal("@AGENTS.md\n", ReadText("CLAUDE.md"));
        Assert.Contains("Wrote the diffview contract in AGENTS.md.", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void AppendsTheContractAndTheReferenceAndKeepsTheRestOfTheFiles(string eol)
    {
        var agents = $"# Agents{eol}{eol}Keep this.";
        var claude = $"# Claude{eol}Be careful.{eol}";
        _repo.WriteFile("AGENTS.md", agents);
        _repo.WriteFile("CLAUDE.md", claude);

        var (exitCode, _, _) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(agents + eol + eol + Contract.Replace("\n", eol, StringComparison.Ordinal), ReadText("AGENTS.md"));
        Assert.Equal(claude + eol + "@AGENTS.md" + eol, ReadText("CLAUDE.md"));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void ReplacesAnExistingSectionAndKeepsEveryOtherByte(string eol)
    {
        var before = "\uFEFF";
        var after = $"{eol}{eol}## After{eol}Mention of <!-- diffview:contract:begin --> in prose.{eol}";
        _repo.WriteFile("AGENTS.md", $"{before}<!-- diffview:contract:begin v0 — old -->{eol}old{eol}<!-- diffview:contract:end -->{after}");

        var (exitCode, _, _) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        var expected = before + Contract.TrimEnd('\n').Replace("\n", eol, StringComparison.Ordinal) + after;
        Assert.Equal([0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(expected[1..])], ReadBytes("AGENTS.md"));
    }

    [Fact]
    public void ASecondRunChangesNothing()
    {
        _repo.WriteFile("AGENTS.md", "# Agents\r\n");
        _repo.WriteFile("CLAUDE.md", "See [AGENTS.md](AGENTS.md).");
        RunDiffview(_repo.RepositoryPath, "init");
        var agents = ReadBytes("AGENTS.md");

        var (exitCode, output, _) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(agents, ReadBytes("AGENTS.md"));
        Assert.Equal("See [AGENTS.md](AGENTS.md).", ReadText("CLAUDE.md"));
        Assert.Contains("AGENTS.md already contains the current contract: left unchanged.", output, StringComparison.Ordinal);
        Assert.Contains("CLAUDE.md already refers to AGENTS.md: left unchanged.", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<!-- diffview:contract:begin -->\n")]
    [InlineData("<!-- diffview:contract:end -->\n")]
    [InlineData("<!-- diffview:contract:end -->\n<!-- diffview:contract:begin -->\n")]
    [InlineData("<!-- diffview:contract:begin -->\n<!-- diffview:contract:end -->\n<!-- diffview:contract:begin -->\n<!-- diffview:contract:end -->\n")]
    public void FailsOnOrphanOrDuplicateMarkersWithoutChangingAnyFile(string agents)
    {
        _repo.WriteFile("AGENTS.md", agents);

        var (exitCode, output, error) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.Contains("marker(s) of the diffview contract", error, StringComparison.Ordinal);
        Assert.Equal(agents, ReadText("AGENTS.md"));
        Assert.False(File.Exists(ConfigPath));
        Assert.False(File.Exists(Path.Combine(_repo.RepositoryPath, "CLAUDE.md")));
    }

    [Fact]
    public void KeepsTheContractWhenClaudeIsALinkToAgents()
    {
        _repo.WriteFile("AGENTS.md", "# Agents\n");
        try
        {
            File.CreateSymbolicLink(Path.Combine(_repo.RepositoryPath, "CLAUDE.md"), "AGENTS.md");
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Skip($"Symbolic links are not available here: {exception.Message}");
        }

        var (exitCode, output, _) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal("# Agents\n\n" + Contract, ReadText("AGENTS.md"));
        Assert.Contains("CLAUDE.md already refers to AGENTS.md: left unchanged.", output, StringComparison.Ordinal);
    }

    [Fact]
    public void FailsOnAFileThatIsNotUtf8()
    {
        File.WriteAllBytes(Path.Combine(_repo.RepositoryPath, "CLAUDE.md"), [0xFF, 0xFE, 0x41]);

        var (exitCode, _, error) = RunDiffview(_repo.RepositoryPath, "init");

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Contains("CLAUDE.md is not valid UTF-8", error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_repo.RepositoryPath, "AGENTS.md")));
    }

    [Fact]
    public void FailsWithAnExplicitMessageOutsideAGitRepository()
    {
        var directory = Path.Combine(TestRepo.TestsRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var (exitCode, output, error) = RunDiffview(directory, "init");

            Assert.Equal(ExitCodes.UsageError, exitCode);
            Assert.Empty(output);
            Assert.Contains("inside the working tree of a Git repository", error, StringComparison.Ordinal);
            // Git's own message follows, for the causes diffview does not recognize.
            Assert.Contains("fatal: not a git repository", error, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(directory, ".diffview.yml")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void WriteNewFileLeavesNoFileWhenTheWriteFails()
    {
        var path = Path.Combine(_repo.RepositoryPath, "partial.yml");

        Assert.Throws<IOException>(() => InitCommand.WriteNewFile(path, new FailingStream()));

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void WriteNewFileNeverReplacesOrDeletesAnExistingFile()
    {
        _repo.WriteFile("existing.yml", "kept");
        var path = Path.Combine(_repo.RepositoryPath, "existing.yml");

        Assert.Throws<IOException>(() => InitCommand.WriteNewFile(path, new MemoryStream([1, 2, 3])));

        Assert.Equal("kept", File.ReadAllText(path));
    }

    // Returns a few bytes, then fails like a device error in the middle of the copy.
    private sealed class FailingStream : MemoryStream
    {
        private bool _returnedFirstChunk;

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_returnedFirstChunk)
            {
                throw new IOException("simulated read failure");
            }
            _returnedFirstChunk = true;
            buffer[0] = (byte)'x';
            return 1;
        }
    }

    // Runs the diffview assembly copied next to the tests by the project reference, through the
    // `dotnet` host on the PATH (the apphost may not find the runtime on every machine).
    private static (int ExitCode, string Output, string Error) RunDiffview(string workingDirectory, params string[] args)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "diffview.dll"));
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }
        // Git must not find a repository above the test directories (the temporary folder could be in one).
        startInfo.Environment["GIT_CEILING_DIRECTORIES"] = TestRepo.TestsRoot;

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        // A hung diffview or git fails the test instead of blocking the whole run.
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"diffview {string.Join(' ', args)} did not exit within one minute.");
        }
        return (process.ExitCode, output, error.Result);
    }
}
