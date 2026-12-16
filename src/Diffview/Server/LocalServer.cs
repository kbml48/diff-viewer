using System.Net;
using System.Text.Json;
using Diffview.Git;
using Diffview.Model;
using Diffview.Output;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Diffview.Server;

// The local view server (SPEC-V1.md, "Réseau"; ARCHITECTURE.md, invariant 7). It listens on 127.0.0.1 only:
// remote use goes through an SSH tunnel. Built from an empty builder so that nothing of the working
// directory or the environment (appsettings.json, ASPNETCORE_* variables) can add an endpoint or change
// the binding: the reviewed repository is untrusted.
internal sealed class LocalServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private LocalServer(WebApplication app, Uri url)
    {
        _app = app;
        Url = url;
    }

    // The address printed and opened, e.g. http://127.0.0.1:4280/: the one Kestrel reports as bound, so
    // that a test of the binding checks the real address.
    public Uri Url { get; }

    // Port 0 picks a free port (tests). A port already in use throws an IOException from Kestrel.
    // git and review serve the file diffs, read from Git on each request; review.Commits (oldest first) is
    // served as /api/commits.
    public static async Task<LocalServer> StartAsync(int port, SummaryDto summary, GitRunner git, Review review, Frontend frontend)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));
        builder.Services.AddRoutingCore();
        // The empty builder has no host lifetime: this one stops the server on Ctrl+C and SIGTERM.
        builder.Host.UseConsoleLifetime(options => options.SuppressStatusMessages = true);

        var app = builder.Build();
        app.Use(RejectForeignHosts);
        // Serialized once: the review is built once per command (ARCHITECTURE.md, "Components and data flow").
        var summaryJson = JsonSerializer.Serialize(summary, JsonOutput.Options);
        app.MapGet("/api/summary", () => Results.Text(summaryJson, "application/json"));
        var commitsJson = JsonSerializer.Serialize(review.Commits.Select(CommitDto.From).ToList(), JsonOutput.Options);
        app.MapGet("/api/commits", () => Results.Text(commitsJson, "application/json"));
        app.MapGet("/api/diff", (HttpContext context) => ServeFileDiff(context, git, review));
        // More specific than the SPA route below: an unknown API path is a 404, never index.html.
        app.Map("/api/{**rest}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Unknown API endpoint"));
        app.MapGet("/{**path}", (string? path) => frontend.Serve(path));

        try
        {
            await app.StartAsync().ConfigureAwait(false);
        }
        catch
        {
            await app.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        return new LocalServer(app, new Uri(new Uri(address), "/"));
    }

    // Completes when the host stops: Ctrl+C or SIGTERM (console lifetime).
    public Task WaitForShutdownAsync() => _app.WaitForShutdownAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    // Only the paths of the review are served (invariant 7): any other path, even of a file that exists,
    // answers 404 before Git runs, so that the view cannot read arbitrary files or revisions.
    private static IResult ServeFileDiff(HttpContext context, GitRunner git, Review review)
    {
        var path = context.Request.Query["path"];
        var file = path.Count == 1 ? review.Files.FirstOrDefault(file => file.Path == path[0]) : null;
        if (file is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "File not in the review",
                detail: "The path query parameter must be the path of one file changed in the reviewed range.");
        }
        // Read synchronously on each request: a local view has one user. A Git failure is reported, not hidden,
        // and so is a working directory deleted while the server runs (DirectoryNotFoundException).
        FileDiffDto diff;
        try
        {
            diff = FileDiffDto.From(file, FileDiffReader.Read(git, review.Range, file));
        }
        catch (Exception exception) when (exception is GitCommandException or GitNotFoundException or DirectoryNotFoundException or InvalidDataException)
        {
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Cannot read the diff", detail: exception.Message);
        }
        return Results.Text(JsonSerializer.Serialize(diff, JsonOutput.Options), "application/json");
    }

    // DNS rebinding protection: a page of another site whose name resolves to 127.0.0.1 sends its own
    // name in the Host header. Only the two names of this server, with its port, are accepted.
    private static Task RejectForeignHosts(HttpContext context, RequestDelegate next)
    {
        var port = context.Connection.LocalPort;
        var host = context.Request.Host.Value ?? string.Empty;
        if (string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, $"localhost:{port}", StringComparison.OrdinalIgnoreCase))
        {
            return next(context);
        }

        return Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Host not allowed",
            detail: $"Open the view at http://127.0.0.1:{port}/ or http://localhost:{port}/.").ExecuteAsync(context);
    }
}
