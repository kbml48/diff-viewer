using System.Net;
using System.Text.Json;
using Diffview.Analyses;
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
    private LocalServer _server = null!;

    // The content of Server/WebDist.
    private const string IndexHtml = "<!doctype html><title>test view</title>\n";
    private const string AppJs = "console.log('test view');\n";

    public async ValueTask InitializeAsync()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit("Add a first file", "Commit of main.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("b.txt", "b\n");
        _repo.Commit("Add a second file", "Commit of the branch.");
        var review = Review.Load(_repo.Git, branch: null, baseRef: "main");
        _summary = SummaryDto.From(review, AnalysisRunner.RunAll(review, Registry.All));
        // Server/WebDist, embedded in this test assembly as Diffview.csproj embeds web/dist.
        _server = await LocalServer.StartAsync(0, _summary, Frontend.Embedded(typeof(LocalServerTests).Assembly));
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
        await using var server = await LocalServer.StartAsync(0, _summary, new Frontend(new Dictionary<string, byte[]>()));

        using var response = await _client.GetAsync(server.Url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("not built", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
