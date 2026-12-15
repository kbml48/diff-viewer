namespace Diffview.Git;

// The diff of one changed file between the merge-base and the tip (SPEC-V1.md, "Périmètre fonctionnel V1",
// point 1). A binary file has IsBinary set and no hunks; a pure rename or a mode change has no hunks either.
internal sealed record FileDiff(bool IsBinary, IReadOnlyList<DiffHunk> Hunks);

// Header: the whole "@@ -a,b +c,d @@ <section>" line, as Git prints it.
internal sealed record DiffHunk(string Header, IReadOnlyList<DiffLine> Lines);

// OldNumber is null for an addition, NewNumber for a deletion. Text is the line without its +/-/space prefix
// nor its line feed. NoNewlineAtEnd: the line is the last one of its side and has no final line feed.
internal sealed record DiffLine(DiffLineKind Kind, int? OldNumber, int? NewNumber, string Text, bool NoNewlineAtEnd);

internal enum DiffLineKind
{
    Context,
    Addition,
    Deletion,
}
