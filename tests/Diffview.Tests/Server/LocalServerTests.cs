using System.Net;
using System.Text.Json;
using Diffview.Analyses;
using Diffview.Git;
using Diffview.Model;
using Diffview.Output;
using Diffview.Server;
using Diffview.Tests.Git;

namespace Diffview.Tests.Server;

// The real server on a free port of 127.0.0.1, serving the summary of a real temporary repository.
public sealed class LocalServerTests : IAsyncLifetime
{
    private readonly TestRepo _repo = new();
    private readonly HttpClient _client = new();
    private SummaryDto _summary = null!;
    private Review _review = null!;
    private LocalServer _server = null!;
    private string _firstBranchSha = null!;
    private string _secondBranchSha = null!;

    // The content of Server/WebDist.
    private const string IndexHtml = "<!doctype html><title>test view</title>\n";
    private const string AppJs = "console.log('test view');\n";

    public async ValueTask InitializeAsync()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.WriteFile("unchanged.txt", "u\n");
        _repo.WriteFile("old name.txt", "1\n2\n3\n4\n5\n");
        _repo.Commit("Add the first files", "Commit of main.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("b.txt", "b\n");
        _repo.WriteFile("a.txt", "a\nz");
        File.Delete(Path.Combine(_repo.RepositoryPath, "old name.txt"));
        _repo.WriteFile("new name.txt", "1\n2\n3\n4\nfive\n");
        _repo.WriteFile("image.bin", "\0\u0001binary");
        _firstBranchSha = _repo.Commit("Change the files", "Commit of the branch.");
        _repo.WriteFile("b.txt", "b\nc\n");
        _repo.WriteFile("c.txt", "c\n");
        _secondBranchSha = _repo.Commit("Extend the second file", "Second commit of the branch.\n\nRisk: b.txt grows\nRisk: c.txt is new");
        var review = Review.Load(_repo.Git, branch: null, baseRef: "main");
        _summary = SummaryDto.From(review, AnalysisRunner.RunAll(review, Registry.All));
        _review = review;
        // Server/WebDist, embedded in this test assembly as Diffview.csproj embeds web/dist.
        _server = await LocalServer.StartAsync(0, _summary, _repo.Git, review, Frontend.Embedded(typeof(LocalServerTests).Assembly));
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        _repo.Dispose();
    }

    // host: the Host header sent instead of the one of the URL, as a page of another site would.
    private async Task<HttpResponseMessage> GetAsync(string path, string? host = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_server.Url, path));
        if (host is not null)
        {
            request.Headers.Host = host;
        }
        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    // Url is the address Kestrel reports as bound, not a constant.
    [Fact]
    public void ListensOnTheLoopbackAddressOnly() =>
        Assert.Equal(IPAddress.Loopback, IPAddress.Parse(_server.Url.Host));

    [Fact]
    public async Task SummaryIsTheJsonOfSummaryJson()
    {
        using var response = await GetAsync("/api/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            JsonSerializer.Serialize(_summary, JsonOutput.Options),
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // The commits of the branch only (not the one of main), oldest first, with the JSON names of CommitDto.
    [Fact]
    public async Task CommitsAreTheCommitsOfTheBranchOldestFirst()
    {
        using var response = await GetAsync("/api/commits");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var commits = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, commits.Count);

        Assert.Equal(_firstBranchSha, commits[0].GetProperty("sha").GetString());
        Assert.Equal("Change the files", commits[0].GetProperty("title").GetString());
        Assert.Equal("Commit of the branch.", commits[0].GetProperty("body").GetString());
        Assert.Empty(commits[0].GetProperty("trailers").EnumerateArray());
        // A rename carries its new path; a binary counts 0 lines.
        Assert.Equal(
            [("a.txt", 1, 0), ("b.txt", 1, 0), ("image.bin", 0, 0), ("new name.txt", 1, 1)],
            commits[0].GetProperty("files").EnumerateArray().Select(file => (file.GetProperty("path").GetString(), file.GetProperty("additions").GetInt32(), file.GetProperty("deletions").GetInt32())));

        Assert.Equal(_secondBranchSha, commits[1].GetProperty("sha").GetString());
        Assert.Equal("Extend the second file", commits[1].GetProperty("title").GetString());
        Assert.Equal("Second commit of the branch.", commits[1].GetProperty("body").GetString());
        Assert.Equal(
            [("Risk", "b.txt grows"), ("Risk", "c.txt is new")],
            commits[1].GetProperty("trailers").EnumerateArray().Select(trailer => (trailer.GetProperty("key").GetString(), trailer.GetProperty("value").GetString())));
        Assert.Equal(
            [("b.txt", 1, 0), ("c.txt", 1, 0)],
            commits[1].GetProperty("files").EnumerateArray().Select(file => (file.GetProperty("path").GetString(), file.GetProperty("additions").GetInt32(), file.GetProperty("deletions").GetInt32())));
    }

    // The Host check covers every endpoint, not only /api/summary: a page of another site must not read the commits.
    [Fact]
    public async Task CommitsAreNotServedToAForeignHost()
    {
        using var response = await GetAsync("/api/commits", $"attacker.example:{_server.Url.Port}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("\"sha\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private async Task<JsonElement> GetDiffAsync(string path)
    {
        using var response = await GetAsync($"/api/diff?path={Uri.EscapeDataString(path)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return json.RootElement.Clone();
    }

    private static string Lines(JsonElement diff) => string.Join(
        " | ",
        diff.GetProperty("hunks").EnumerateArray().SelectMany(hunk => hunk.GetProperty("lines").EnumerateArray()).Select(line =>
            $"{line.GetProperty("kind").GetString()} {line.GetProperty("oldNumber").GetRawText()} {line.GetProperty("newNumber").GetRawText()} "
            + $"{line.GetProperty("text").GetString()} {line.GetProperty("noNewlineAtEnd").GetBoolean()}"));

    [Fact]
    public async Task TheDiffOfAModifiedFileHasItsHunks()
    {
        var diff = await GetDiffAsync("a.txt");

        Assert.Equal("modified", diff.GetProperty("status").GetString());
        Assert.False(diff.GetProperty("isBinary").GetBoolean());
        Assert.Equal("@@ -1 +1,2 @@", diff.GetProperty("hunks")[0].GetProperty("header").GetString());
        Assert.Equal("context 1 1 a False | addition null 2 z True", Lines(diff));
    }

    [Fact]
    public async Task TheDiffOfARenamedFileComparesItsTwoPaths()
    {
        var diff = await GetDiffAsync("new name.txt");

        Assert.Equal("renamed", diff.GetProperty("status").GetString());
        Assert.Equal("old name.txt", diff.GetProperty("oldPath").GetString());
        Assert.Equal("context 2 2 2 False | context 3 3 3 False | context 4 4 4 False | deletion 5 null 5 False | addition null 5 five False", Lines(diff));
    }

    [Fact]
    public async Task TheDiffOfABinaryFileHasNoContent()
    {
        var diff = await GetDiffAsync("image.bin");

        Assert.True(diff.GetProperty("isBinary").GetBoolean());
        Assert.Empty(diff.GetProperty("hunks").EnumerateArray());
    }

    // Only the paths of the review are served (ARCHITECTURE.md, invariant 7): an unchanged file, the old path of a
    // rename, a path outside the repository, a pathspec or an option are all rejected before Git runs.
    [Theory]
    [InlineData("/api/diff")]
    [InlineData("/api/diff?path=")]
    [InlineData("/api/diff?path=unchanged.txt")]
    [InlineData("/api/diff?path=old%20name.txt")]
    [InlineData("/api/diff?path=../a.txt")]
    [InlineData("/api/diff?path=*.txt")]
    [InlineData("/api/diff?path=--output=x")]
    [InlineData("/api/diff?path=a.txt&path=b.txt")]
    public async Task PathsOutsideTheReviewAreNotFound(string url)
    {
        using var response = await GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    // The working directory deleted while the server runs (GitRunner checks it before each call, so a directory that
    // never existed is the same case): the view gets a problem it can show, not a dropped connection.
    [Fact]
    public async Task ADiffInADeletedWorkingDirectoryIsAServerError()
    {
        var missingDirectory = Path.Combine(_repo.CreateDirectoryOutsideRepository(), "deleted");
        await using var server = await LocalServer.StartAsync(0, _summary, new GitRunner(missingDirectory), _review, new Frontend(new Dictionary<string, byte[]>()));

        using var response = await _client.GetAsync(new Uri(server.Url, "/api/diff?path=a.txt"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Cannot read the diff", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    public async Task TheNamesOfTheServerWithItsPortAreAccepted(string name)
    {
        using var response = await GetAsync("/api/summary", $"{name}:{_server.Url.Port}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("attacker.example")]
    [InlineData("attacker.example:{port}")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("localhost:1")]
    [InlineData("localhost.attacker.example:{port}")]
    [InlineData("[::1]:{port}")]
    public async Task ForeignHostHeadersAreRejected(string host)
    {
        using var response = await GetAsync("/api/summary", host.Replace("{port}", $"{_server.Url.Port}", StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("\"verdict\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/a/route/of/the/view")]
    [InlineData("/files/src/Program.cs")]
    [InlineData("/missing.js")]
    public async Task TheRootAndTheRoutesOfTheViewServeIndexHtml(string path)
    {
        using var response = await GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnAssetIsServedWithItsContentType()
    {
        using var response = await GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(AppJs, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // A missing asset must not get index.html, which the browser would try to run as a script.
    [Fact]
    public async Task AMissingAssetIsNotFound()
    {
        using var response = await GetAsync("/assets/missing.js");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/unknown")]
    [InlineData("/api")]
    [InlineData("/api/")]
    [InlineData("/api/summary/more")]
    public async Task AnUnknownApiPathIsNotFoundAndNeverTheView(string path)
    {
        using var response = await GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TheViewIsBehindTheHostCheck()
    {
        using var response = await GetAsync("/", "attacker.example");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WithoutTheBuiltViewTheRootSaysSo()
    {
        await using var server = await LocalServer.StartAsync(0, _summary, _repo.Git, _review, new Frontend(new Dictionary<string, byte[]>()));

        using var response = await _client.GetAsync(server.Url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("not built", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
