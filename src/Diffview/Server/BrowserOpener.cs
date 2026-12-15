using System.ComponentModel;
using System.Diagnostics;

namespace Diffview.Server;

// Opens the view in the default browser: the one place outside Diffview.Git that starts a process
// (ARCHITECTURE.md, invariant 1). A failure is only reported: the server keeps running and its URL is printed.
internal static class BrowserOpener
{
    public static void Open(Uri url, TextWriter error)
    {
        var startInfo = OpenerFor(url);
        try
        {
            using var process = Process.Start(startInfo);
            // explorer.exe (WSL) returns 1 even when it opens the page: only a failure to start is reliable.
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            error.WriteLine($"warning: cannot open the browser ({exception.Message}); open {url} yourself.");
        }
    }

    private static ProcessStartInfo OpenerFor(Uri url)
    {
        if (OperatingSystem.IsWindows())
        {
            return new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true };
        }

        // WSL has no Linux browser by default: hand the URL to Windows. Windows executables are on the PATH
        // of WSL unless the user disabled the interop.
        var program = IsWsl() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
        var startInfo = new ProcessStartInfo(program) { UseShellExecute = false };
        startInfo.ArgumentList.Add(url.AbsoluteUri);
        return startInfo;
    }

    private static bool IsWsl() =>
        OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WSL_DISTRO_NAME") is { Length: > 0 };
}
