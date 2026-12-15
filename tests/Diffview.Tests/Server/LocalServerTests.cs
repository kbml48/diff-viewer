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

    public async ValueTask InitializeAsync()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit("Add a first file", "Commit of main.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("b.txt", "b\n");
        _repo.Commit("Add a second file", "Commit of the branch.");
        var review = Review.Load(_repo.Git, branch: null, baseRef: "main");
        _summary = SummaryDto.From(review, AnalysisRunner.RunAll(review, Registry.All));
        _server = await LocalServer.StartAsync(0, _summary);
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
}
