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
        Assert.Equal(".diffview.yml already exists: left unchanged.", output.TrimEnd());
        Assert.Empty(error);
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
