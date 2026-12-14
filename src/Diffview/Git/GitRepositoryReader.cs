namespace Diffview.Git;

// The IRepositoryReader of a real repository. Files of a commit are read through Git; files under the
// Git common directory are read directly: they are diffview's own files (execution reports), not Git internals.
internal sealed class GitRepositoryReader(GitRunner git, string gitCommonDir) : IRepositoryReader
{
    public string? ReadFileAt(string sha, string path)
    {
        // `--batch` reads one object name per line and drops a final CR: a line break, CR or NUL would make
        // it read another name. In "<rev>:<path>", a path starting with "./" or "../" is resolved from the
        // working directory, not from the repository root.
        if ($"{sha}{path}".IndexOfAny(['\n', '\r', '\0']) >= 0 || path.StartsWith("./", StringComparison.Ordinal)
            || path.StartsWith("../", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid object name '{sha}:{path}'.");
        }
        // cat-file --batch answers "<name> missing" instead of failing, which tells an absent file from a
        // Git error, and never applies filters or textconv (no --filters, no --textconv).
        var output = git.RunWithInput($"{sha}:{path}\n", "cat-file", "--batch");
        var headerEnd = output.IndexOf('\n', StringComparison.Ordinal);
        var headerLine = headerEnd < 0 ? output : output[..headerEnd];
        // "<sha>:<path> missing" repeats the name, which may hold spaces: matched before splitting.
        if (headerLine == $"{sha}:{path} missing")
        {
            return null;
        }
        // Otherwise "<object id> <type> <size>", without spaces in any field.
        var header = headerLine.Split(' ');
        return header switch
        {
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
        // A rooted or "../" path would read outside the common directory. The check is textual: a symbolic
        // link inside the common directory is followed, as only the local user can create one there.
        if (!fullPath.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{relativePath}' is not a path under the Git common directory.");
        }
        return File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
    }
}
