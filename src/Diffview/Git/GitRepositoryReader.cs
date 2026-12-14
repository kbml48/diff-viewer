namespace Diffview.Git;

// The IRepositoryReader of a real repository. Files of a commit are read through Git; files under the
// Git common directory are read directly: they are diffview's own files (execution reports), not Git internals.
internal sealed class GitRepositoryReader(GitRunner git, string gitCommonDir) : IRepositoryReader
{
    public string? ReadFileAt(string sha, string path)
    {
        // `--batch` reads one object name per line: a line break would make it read two names.
        if (sha.Contains('\n', StringComparison.Ordinal) || path.Contains('\n', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid object name '{sha}:{path}'.");
        }
        // cat-file --batch answers "<name> missing" instead of failing, which tells an absent file from a
        // Git error, and never applies filters or textconv (no --filters, no --textconv).
        var output = git.RunWithInput($"{sha}:{path}\n", "cat-file", "--batch");
        var headerEnd = output.IndexOf('\n', StringComparison.Ordinal);
        var header = (headerEnd < 0 ? output : output[..headerEnd]).Split(' ');
        return header switch
        {
            [_, "missing"] => null,
            // A directory or a submodule at that path is not a file either.
            [_, "tree" or "commit", _] => null,
            // The content is followed by one line feed, which is not part of it.
            [_, "blob", _] when output.EndsWith('\n') => output[(headerEnd + 1)..^1],
            _ => throw new InvalidDataException(
                $"Unexpected output from Git while reading '{path}' at {sha}: '{string.Join(' ', header)}'."),
        };
    }

    public string? ReadCommonDirFile(string relativePath)
    {
        var root = Path.GetFullPath(gitCommonDir);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        // A rooted or "../" path would read outside the common directory.
        if (!fullPath.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{relativePath}' is not a path under the Git common directory.");
        }
        return File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
    }
}
