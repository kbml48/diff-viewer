using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;

namespace Diffview.Server;

// The React SPA (web/dist), embedded in the binary by Diffview.csproj under resource names "web/<path>".
// Files are looked up in a dictionary, never on disk: a request path cannot reach anything else.
internal sealed class Frontend
{
    private const string ResourcePrefix = "web/";

    // Vite's build.assetsDir (default).
    private const string AssetsDirectory = "assets/";

    private static readonly FileExtensionContentTypeProvider _contentTypes = new();

    // Served when diffview was built without web/dist (a .NET build does not require npm).
    private const string NotBuiltPage = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>diffview</title></head>
        <body>
        <h1>diffview</h1>
        <p>The web view is not built into this binary: run <code>npm run build</code> in <code>web/</code>,
        then build diffview again. The API is available under <code>/api/</code>.</p>
        </body>
        </html>
        """;

    // Keys are paths relative to web/dist, with "/" separators and no leading slash.
    private readonly IReadOnlyDictionary<string, byte[]> _files;

    public Frontend(IReadOnlyDictionary<string, byte[]> files) => _files = files;

    // Read once at startup: web/dist weighs a few hundred kilobytes. The assembly is a parameter for the
    // tests, which embed a fixture under the same resource names.
    public static Frontend Embedded(Assembly? assembly = null)
    {
        assembly ??= typeof(Frontend).Assembly;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            // %(RecursiveDir) uses "\" when the binary is built on Windows.
            files[name[ResourcePrefix.Length..].Replace('\\', '/')] = Read(assembly, name);
        }
        return new Frontend(files);
    }

    // An existing file is served as is. Any other path is a route of the SPA and gets index.html, even with
    // a dot in it (a file path or a branch name in a route), except under assets/, where Vite writes the
    // scripts and stylesheets: a missing asset is a 404, not an HTML page the browser would fail to run.
    public IResult Serve(string? path)
    {
        path ??= string.Empty;
        if (path.Length > 0 && _files.TryGetValue(path, out var file))
        {
            return Results.Bytes(file, ContentTypeOf(path));
        }
        if (path.StartsWith(AssetsDirectory, StringComparison.Ordinal))
        {
            return Results.NotFound();
        }
        return _files.TryGetValue("index.html", out var index)
            ? Results.Bytes(index, "text/html; charset=utf-8")
            : Results.Content(NotBuiltPage, "text/html; charset=utf-8");
    }

    // Vite writes UTF-8: text types say so, so that index.html gets the same header by name or as a route.
    private static string ContentTypeOf(string path) =>
        !_contentTypes.TryGetContentType(path, out var contentType) ? "application/octet-stream"
        : contentType.StartsWith("text/", StringComparison.Ordinal) ? $"{contentType}; charset=utf-8"
        : contentType;

    private static byte[] Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
