using System.Globalization;

namespace Diffview.Git;

// Lists the non-merge commits of MergeBase..BranchSha, oldest first, with two Git processes whatever the
// number of commits: one `git log` for the messages and trailers, one `git log --numstat` for the files.
internal static class CommitReader
{
    // Unit separator between a trailer key and its value: a key only holds letters, digits and '-', so
    // the first one always ends the key, whatever the value contains.
    private const char KeyValueSeparator = '\u001f';

    // Five fields per commit. %(trailers) without options is the trailer block exactly as written, which
    // locates it in %b; the second one has one "<key>\x1f<value>" line per trailer. key_value_separator
    // needs Git 2.31, the oldest version diffview accepts (ReviewRange).
    private const string MessageFormat =
        "--format=%H%x00%s%x00%b%x00%(trailers)%x00%(trailers:only,unfold,key_value_separator=%x1f)";
    private const int MessageFields = 5;

    public static IReadOnlyList<Commit> Read(GitRunner git, ReviewRange range)
    {
        var revisions = $"{range.MergeBase}..{range.BranchSha}";
        // --topo-order then --reverse: a parent always comes before its children, even with clock skew.
        // --encoding: messages are re-encoded to UTF-8 whatever i18n.logOutputEncoding says.
        string[] selection = ["--no-merges", "--topo-order", "--reverse", "-z", "--encoding=UTF-8"];

        var messages = git.RunNullSeparated("log", [.. selection, MessageFormat, revisions]);
        if (messages.Count % MessageFields != 0)
        {
            throw Unexpected($"{messages.Count} message fields, not a multiple of {MessageFields}");
        }
        var shas = Enumerable.Range(0, messages.Count / MessageFields)
            .Select(index => messages[index * MessageFields])
            .ToList();
        // Same options as ChangedFileReader, so that both list the same paths.
        var files = ReadFiles(
            git.RunNullSeparated(
                "log",
                [.. selection, "--format=%H", "--numstat", "-M", "--no-relative", "--ignore-submodules=none", revisions]),
            shas);

        return shas.Select((sha, index) =>
        {
            var field = index * MessageFields;
            var body = messages[field + 2];
            var trailerBlock = messages[field + 3];
            var blockStart = body.LastIndexOf(trailerBlock, StringComparison.Ordinal);
            if (blockStart < 0)
            {
                throw Unexpected($"trailer block of {sha} not found in its body");
            }
            return new Commit(
                sha, messages[field + 1], body[..blockStart].TrimStart('\n').TrimEnd(), ReadTrailers(messages[field + 4], sha), files[index]);
        }).ToList();
    }

    private static List<Trailer> ReadTrailers(string lines, string sha) =>
        lines.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(KeyValueSeparator, 2) is [var key, var value]
                ? new Trailer(key, value)
                : throw Unexpected($"trailer line '{line}' of {sha}"))
            .ToList();

    // Each commit is its sha, then its numstat records, the first one preceded by "\n". A commit without
    // file (empty commit) has no record. A numstat record always holds a tab, a sha never does.
    private static List<List<CommitFile>> ReadFiles(IReadOnlyList<string> records, List<string> shas)
    {
        var files = new List<List<CommitFile>>();
        var position = 0;
        while (position < records.Count)
        {
            var sha = records[position++];
            if (files.Count == shas.Count || sha != shas[files.Count])
            {
                throw Unexpected($"commit '{sha}' instead of the commit list of the messages");
            }
            var commitFiles = new List<CommitFile>();
            while (position < records.Count && records[position].Contains('\t', StringComparison.Ordinal))
            {
                commitFiles.Add(ReadNumstatEntry(records, ref position));
            }
            files.Add(commitFiles);
        }
        if (files.Count != shas.Count)
        {
            throw Unexpected("fewer commits in the file list than in the messages");
        }
        return files;
    }

    // "<additions>\t<deletions>\t<path>", or "<additions>\t<deletions>\t" followed by the old and new
    // paths for a rename. A binary file has "-" for both counts.
    private static CommitFile ReadNumstatEntry(IReadOnlyList<string> records, ref int position)
    {
        var fields = records[position++].TrimStart('\n').Split('\t', 3);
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
        return fields is ["-", "-", _]
            ? new CommitFile(path, 0, 0)
            : new CommitFile(path, ParseCount(fields[0]), ParseCount(fields[1]));
    }

    private static int ParseCount(string field) =>
        int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw Unexpected($"line count '{field}'");

    private static string Next(IReadOnlyList<string> records, ref int position) =>
        position < records.Count ? records[position++] : throw Unexpected("truncated log output");

    private static InvalidDataException Unexpected(string detail) =>
        new($"Unexpected output from Git while listing the commits: {detail}.");
}
