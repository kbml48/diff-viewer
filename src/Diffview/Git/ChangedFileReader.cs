using System.Globalization;

namespace Diffview.Git;

// Lists the files changed in MergeBase..BranchSha with two Git processes, whatever the number of files:
// one `git diff --raw --numstat` (statuses, paths, new blob ids, line counts) and one
// `git cat-file --batch-check` (blob sizes).
internal static class ChangedFileReader
{
    // Mode of a deleted side, and of a submodule (its object is a commit, absent from this repository).
    private const string NoFileMode = "000000";
    private const string SubmoduleMode = "160000";

    private sealed record RawEntry(string NewMode, string NewSha, char Status, string Path, string? OldPath);

    public static IReadOnlyList<ChangedFile> Read(GitRunner git, ReviewRange range)
    {
        // -z: paths are printed as is (spaces, accents, quotes), NUL-separated. --no-relative: paths stay
        // relative to the repository root even if diff.relative is set and diffview runs from a subfolder.
        // Known limit (#117): Git reads the binary attribute from the working tree's .gitattributes, so
        // the reviewed branch can mark text files binary and count 0 lines for them.
        // A submodule counts one "Subproject commit" line per side. --ignore-submodules=none: a branch's
        // .gitmodules (ignore = all) or the user's diff.ignoreSubmodules cannot hide a submodule change.
        var records = git.RunNullSeparated(
            "diff", "--raw", "--numstat", "-z", "-M", "--no-abbrev", "--no-relative", "--no-color",
            "--ignore-submodules=none",
            range.MergeBase, range.BranchSha);

        // Git prints every raw record, then every numstat record, both in the same file order.
        var position = 0;
        var rawEntries = new List<RawEntry>();
        while (position < records.Count && records[position].StartsWith(':'))
        {
            rawEntries.Add(ReadRawEntry(records, ref position));
        }
        var sizes = ReadBlobSizes(git, rawEntries);

        var files = new List<ChangedFile>(rawEntries.Count);
        foreach (var raw in rawEntries)
        {
            var (additions, deletions, isBinary, numstatPath) = ReadNumstatEntry(records, ref position);
            if (numstatPath != raw.Path)
            {
                throw Unexpected($"numstat path '{numstatPath}' does not match raw path '{raw.Path}'");
            }
            var status = raw.Status switch
            {
                'A' => ChangeStatus.Added,
                'D' => ChangeStatus.Deleted,
                'R' => ChangeStatus.Renamed,
                // T: the type changed (e.g. a file became a symbolic link), still a modification to review.
                'M' or 'T' => ChangeStatus.Modified,
                _ => throw Unexpected($"status '{raw.Status}' for '{raw.Path}'"),
            };
            sizes.TryGetValue(raw.NewSha, out var size);
            files.Add(new ChangedFile(
                raw.Path, raw.OldPath, status, additions, deletions, isBinary, IsBlob(raw) ? size : null));
        }
        if (position != records.Count)
        {
            throw Unexpected("more numstat records than raw records");
        }
        return files;
    }

    // ":<old mode> <new mode> <old sha> <new sha> <status>", then the path, or the old and new paths
    // for a rename (status R<similarity>).
    private static RawEntry ReadRawEntry(IReadOnlyList<string> records, ref int position)
    {
        var fields = records[position++].Split(' ');
        if (fields.Length != 5 || fields[4].Length == 0)
        {
            throw Unexpected($"raw record '{records[position - 1]}'");
        }
        var status = fields[4][0];
        var oldPath = status == 'R' ? Next(records, ref position) : null;
        return new RawEntry(fields[1], fields[3], status, Next(records, ref position), oldPath);
    }

    // "<additions>\t<deletions>\t<path>", or "<additions>\t<deletions>\t" followed by the old and new
    // paths for a rename. A binary file has "-" for both counts.
    private static (int Additions, int Deletions, bool IsBinary, string Path) ReadNumstatEntry(
        IReadOnlyList<string> records, ref int position)
    {
        var fields = Next(records, ref position).Split('\t', 3);
        if (fields.Length != 3)
        {
            throw Unexpected($"numstat record '{records[position - 1]}'");
        }
        var path = fields[2];
        if (path.Length == 0)
        {
            Next(records, ref position);
            path = Next(records, ref position);
        }
        if (fields[0] == "-" && fields[1] == "-")
        {
            return (0, 0, true, path);
        }
        return (ParseCount(fields[0]), ParseCount(fields[1]), false, path);
    }

    private static Dictionary<string, long> ReadBlobSizes(GitRunner git, List<RawEntry> entries)
    {
        var shas = entries.Where(IsBlob).Select(entry => entry.NewSha).Distinct().ToList();
        if (shas.Count == 0)
        {
            return [];
        }
        var output = git.RunWithInput(
            string.Concat(shas.Select(sha => sha + "\n")), "cat-file", "--batch-check=%(objectname) %(objectsize)");
        var sizes = new Dictionary<string, long>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // A missing object answers "<sha> missing", which fails the parse below.
            var fields = line.Split(' ');
            if (fields.Length != 2
                || !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            {
                throw Unexpected($"cat-file answer '{line}'");
            }
            sizes[fields[0]] = size;
        }
        if (shas.Any(sha => !sizes.ContainsKey(sha)))
        {
            throw Unexpected("cat-file did not return the size of every blob");
        }
        return sizes;
    }

    private static bool IsBlob(RawEntry entry) => entry.NewMode is not (NoFileMode or SubmoduleMode);

    private static int ParseCount(string field) =>
        int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw Unexpected($"line count '{field}'");

    private static string Next(IReadOnlyList<string> records, ref int position) =>
        position < records.Count ? records[position++] : throw Unexpected("truncated diff output");

    private static InvalidDataException Unexpected(string detail) =>
        new($"Unexpected output from Git while listing the changed files: {detail}.");
}
