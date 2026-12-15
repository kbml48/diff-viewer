using System.Globalization;
using System.Text.RegularExpressions;

namespace Diffview.Git;

// Parses the `git diff` output of one file into hunks. The output may hold several file sections: Git
// prints a type change (e.g. a file becoming a symbolic link) as a deletion followed by an addition; their
// hunks are kept in order. Lines of a hunk are counted from its header rather than recognised by their
// prefix, so that a content line such as "--- x" or "diff --git" is never read as a file header.
internal static partial class UnifiedDiffParser
{
    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@")]
    private static partial Regex HunkHeader();

    public static FileDiff Parse(string output)
    {
        var lines = output.Split('\n');
        // The output ends with a line feed: the empty string after it is not a line.
        var count = lines.Length > 0 && lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
        var hunks = new List<DiffHunk>();
        var isBinary = false;
        var position = 0;
        while (position < count)
        {
            var line = lines[position++];
            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                hunks.Add(ReadHunk(line, lines, count, ref position));
            }
            else if (line.StartsWith("Binary files ", StringComparison.Ordinal) && line.EndsWith(" differ", StringComparison.Ordinal))
            {
                isBinary = true;
            }
            else if (line.StartsWith('\\'))
            {
                throw Unexpected($"'{line}' outside a hunk");
            }
            // Any other line is a file header line (diff --git, index, mode, rename, ---, +++): the file is
            // already known from the range, so they are skipped.
        }
        return new FileDiff(isBinary, hunks);
    }

    private static DiffHunk ReadHunk(string header, string[] lines, int count, ref int position)
    {
        var match = HunkHeader().Match(header);
        if (!match.Success)
        {
            throw Unexpected($"hunk header '{header}'");
        }
        var oldNumber = Number(match.Groups[1]);
        var oldLeft = match.Groups[2].Success ? Number(match.Groups[2]) : 1;
        var newNumber = Number(match.Groups[3]);
        var newLeft = match.Groups[4].Success ? Number(match.Groups[4]) : 1;

        var hunkLines = new List<DiffLine>();
        while (oldLeft > 0 || newLeft > 0 || (position < count && lines[position].StartsWith('\\')))
        {
            if (position >= count)
            {
                throw Unexpected($"hunk '{header}' is truncated");
            }
            var line = lines[position++];
            var text = line.Length > 0 ? line[1..] : string.Empty;
            switch (line.Length > 0 ? line[0] : ' ')
            {
                case ' ' when oldLeft > 0 && newLeft > 0:
                    hunkLines.Add(new DiffLine(DiffLineKind.Context, oldNumber++, newNumber++, text, false));
                    oldLeft--;
                    newLeft--;
                    break;
                case '-' when oldLeft > 0:
                    hunkLines.Add(new DiffLine(DiffLineKind.Deletion, oldNumber++, null, text, false));
                    oldLeft--;
                    break;
                case '+' when newLeft > 0:
                    hunkLines.Add(new DiffLine(DiffLineKind.Addition, null, newNumber++, text, false));
                    newLeft--;
                    break;
                // "\ No newline at end of file" (worded in the user's language) follows the line it is about.
                case '\\' when hunkLines.Count > 0:
                    hunkLines[^1] = hunkLines[^1] with { NoNewlineAtEnd = true };
                    break;
                default:
                    throw Unexpected($"line '{line}' in hunk '{header}'");
            }
        }
        return new DiffHunk(header, hunkLines);
    }

    private static int Number(Group group) =>
        int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw Unexpected($"line number '{group.Value}'");

    private static InvalidDataException Unexpected(string detail) =>
        new($"Unexpected output from Git while reading a file diff: {detail}.");
}
