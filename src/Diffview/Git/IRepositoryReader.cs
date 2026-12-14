namespace Diffview.Git;

// Read-only access to the reviewed repository for the analyses (ARCHITECTURE.md, "Shared model"):
// they never get a GitRunner, so they cannot run arbitrary Git commands, and tests fake this interface.
internal interface IRepositoryReader
{
    // The content of the file at `path` (relative to the repository root, '/' separators, no leading "./") in
    // commit `sha`, decoded as UTF-8; a symbolic link reads as its target path. Null when the commit has no file
    // at that path.
    string? ReadFileAt(string sha, string path);

    // The content of a file under the Git common directory (e.g. "diffview/<sha>.json"), decoded as UTF-8.
    // Null when the file does not exist.
    string? ReadCommonDirFile(string relativePath);
}
