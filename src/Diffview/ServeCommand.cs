using System.Net.Sockets;
using Diffview.Git;
using Diffview.Model;
using Diffview.Output;
using Diffview.Server;

namespace Diffview;

// The default command, `diffview [branch]` (SPEC-V1.md, "Interface CLI"): builds the review once, serves it
// on 127.0.0.1 until Ctrl+C, and opens it in the browser. Errors building the review propagate before the
// server starts: Program.Run reports them with exit code 2.
internal static class ServeCommand
{
    // Fixed rather than random, so that an SSH tunnel (`ssh -L 4280:127.0.0.1:4280`) can be written once.
    public const int DefaultPort = 4280;

    public static int Run(GitRunner git, Review review, IReadOnlyList<IAnalysis> analyses, int port, bool open, TextWriter output, TextWriter error)
    {
        var summary = SummaryDto.From(review, AnalysisRunner.RunAll(review, analyses));
        LocalServer server;
        try
        {
            server = LocalServer.StartAsync(port, summary, git, review, Frontend.Embedded()).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            // Kestrel reports a port in use as an IOException; other bind failures (e.g. a port the system
            // refuses) surface as a SocketException.
            error.WriteLine($"error: cannot listen on 127.0.0.1:{port}: {exception.Message} Choose another port with --port.");
            return ExitCodes.UsageError;
        }

        try
        {
            output.WriteLine($"diffview is serving {review.Range.Branch} against {review.Range.BaseName} at {server.Url}");
            output.WriteLine("Press Ctrl+C to stop.");
            output.Flush();
            if (open)
            {
                BrowserOpener.Open(server.Url, error);
            }
            server.WaitForShutdownAsync().GetAwaiter().GetResult();
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        return ExitCodes.Success;
    }
}
