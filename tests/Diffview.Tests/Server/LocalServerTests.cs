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
    private string _firstBranchSha = null!;
    private string _secondBranchSha = null!;

    public async ValueTask InitializeAsync()
    {
        _repo.WriteFile("a.txt", "a\n");
        _repo.Commit("Add a first file", "Commit of main.");
        _repo.CreateBranch("feature");
        _repo.WriteFile("b.txt", "b\n");
        _firstBranchSha = _repo.Commit("Add a second file", "Commit of the branch.");
        _repo.WriteFile("b.txt", "b\nc\n");
        _repo.WriteFile("c.txt", "c\n");
        _secondBranchSha = _repo.Commit("Extend the second file", "Second commit of the branch.\n\nRisk: b.txt grows\nRisk: c.txt is new");
        var review = Review.Load(_repo.Git, branch: null, baseRef: "main");
        _summary = SummaryDto.From(review, AnalysisRunner.RunAll(review, Registry.All));
        _server = await LocalServer.StartAsync(0, _summary, [.. review.Commits.Select(CommitDto.From)]);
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
        Assert.Equal("Add a second file", commits[0].GetProperty("title").GetString());
        Assert.Equal("Commit of the branch.", commits[0].GetProperty("body").GetString());
        Assert.Empty(commits[0].GetProperty("trailers").EnumerateArray());
        var firstFile = Assert.Single(commits[0].GetProperty("files").EnumerateArray());
        Assert.Equal(("b.txt", 1, 0), (firstFile.GetProperty("path").GetString(), firstFile.GetProperty("additions").GetInt32(), firstFile.GetProperty("deletions").GetInt32()));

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
