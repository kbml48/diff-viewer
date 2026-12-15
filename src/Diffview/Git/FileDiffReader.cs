namespace Diffview.Git;

// Reads the diff of one file of the range (ChangedFileReader lists them) with one `git diff`.
internal static class FileDiffReader
{
    public static FileDiff Read(GitRunner git, ReviewRange range, ChangedFile file)
    {
        // The same options as ChangedFileReader, so that the hunks match its counts (-M, submodules).
        // --unified=3 and the a/ b/ prefixes ignore diff.context, diff.noprefix and diff.mnemonicPrefix.
        // --submodule=short ignores diff.submodule. A rename is only detected when both of its paths are in
        // the pathspec. ":(top,literal)" reads a path from the repository root, not from the working directory
        // (a subfolder), and keeps a path such as "*.cs" from matching other files; "--" keeps it from being an option.
        string[] paths = file.OldPath is null ? [file.Path] : [file.OldPath, file.Path];
        var output = git.Run(
            "diff", ["--no-color", "--no-relative", "-M", "--unified=3", "--src-prefix=a/", "--dst-prefix=b/",
            "--ignore-submodules=none", "--submodule=short", range.MergeBase, range.BranchSha, "--", .. paths.Select(path => $":(top,literal){path}")]);
        return UnifiedDiffParser.Parse(output);
    }
}
