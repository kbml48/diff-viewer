using System.Net;
using System.Net.Sockets;
using Diffview.Tests.Git;
using static Diffview.Tests.Fixtures.DiffviewProcess;

namespace Diffview.Tests;

// The default command as a real process. A server that starts runs until Ctrl+C, so these tests only cover
// the cases where it stops by itself; serving is covered in-process by Server/LocalServerTests.
public class ServeCommandTests
{
    private static TestRepo NewRepoWithABranch()
    {
        var repo = new TestRepo();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("Add a first file", "Commit of main.");
        repo.CreateBranch("feature");
        return repo;
    }

    [Fact]
    public void APortInUseIsAnExplicitEnvironmentError()
    {
        using var repo = NewRepoWithABranch();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var (exitCode, output, error) = RunDiffview(
            repo.RepositoryPath, ["--port", $"{port}", "--no-open"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.StartsWith($"error: cannot listen on 127.0.0.1:{port}: ", error, StringComparison.Ordinal);
        Assert.Contains("Choose another port with --port.", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DoubleDashReadsASubcommandNameAsTheBranchToServe()
    {
        using var repo = NewRepoWithABranch();

        // No branch is named `check`: the range cannot be resolved, before any server starts.
        var (exitCode, output, error) = RunDiffview(
            repo.RepositoryPath, ["--no-open", "--", "check"], repo.IsolatedEnvironment);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Empty(output);
        Assert.StartsWith("error: ", error, StringComparison.Ordinal);
        Assert.Contains("'check'", error, StringComparison.Ordinal);
    }
}
