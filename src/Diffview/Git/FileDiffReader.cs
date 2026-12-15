namespace Diffview.Git;

// Reads the diff of one file of the range (ChangedFileReader lists them) with one `git diff`.
internal static class FileDiffReader
{
    public static FileDiff Read(GitRunner git, ReviewRange range, ChangedFile file)
    {
        // The same options as ChangedFileReader, so that the hunks match its counts (-M, submodules).
        // --unified=3 and the a/ b/ prefixes ignore diff.context, diff.noprefix and diff.mnemonicPrefix.
        // A rename is only detected when both of its paths are in the pathspec. ":(literal)" keeps a path
        // such as "*.cs" from matching other files, and "--" keeps any path from being read as an option.
        string[] paths = file.OldPath is null ? [file.Path] : [file.OldPath, file.Path];
        var output = git.Run(
            "diff", ["--no-color", "--no-relative", "-M", "--unified=3", "--src-prefix=a/", "--dst-prefix=b/",
            "--ignore-submodules=none", range.MergeBase, range.BranchSha, "--", .. paths.Select(path => $":(literal){path}")]);
        return UnifiedDiffParser.Parse(output);
    }
}
