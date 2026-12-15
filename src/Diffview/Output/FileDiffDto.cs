using Diffview.Git;

namespace Diffview.Output;

// The JSON of /api/diff?path=<path> (ARCHITECTURE.md, "Server / web boundary"): the hunks of one changed file.
// path and oldPath: as in FileDto. hunks: empty for a binary file, a pure rename or a mode change.
internal sealed record FileDiffDto(string Path, string? OldPath, ChangeStatus Status, bool IsBinary, IReadOnlyList<HunkDto> Hunks)
{
    public static FileDiffDto From(ChangedFile file, FileDiff diff) => new(
        file.Path,
        file.OldPath,
        file.Status,
        diff.IsBinary,
        [.. diff.Hunks.Select(hunk => new HunkDto(
            hunk.Header,
            [.. hunk.Lines.Select(line => new DiffLineDto(line.Kind, line.OldNumber, line.NewNumber, line.Text, line.NoNewlineAtEnd))]))]);
}

// header: the whole "@@ -a,b +c,d @@ <section>" line.
internal sealed record HunkDto(string Header, IReadOnlyList<DiffLineDto> Lines);

// kind: "context", "addition" or "deletion". oldNumber: null for an addition; newNumber: null for a deletion.
// text: without the +/-/space prefix. noNewlineAtEnd: the last line of its side, without a final line feed.
internal sealed record DiffLineDto(DiffLineKind Kind, int? OldNumber, int? NewNumber, string Text, bool NoNewlineAtEnd);
