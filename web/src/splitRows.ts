import type { DiffLine } from "./api/types.ts";

// One row of the side-by-side diff: the old side on the left, the new side on the right; null is an
// empty cell.
export interface SplitRow {
  old: DiffLine | null;
  new: DiffLine | null;
}

// Lays the lines of one hunk out in rows, without sorting or dropping any: a context line fills both
// sides of its row; in each block of changed lines between two context lines, the n-th deletion sits
// beside the n-th addition and the shorter side is padded with empty cells.
export function splitRows(lines: readonly DiffLine[]): SplitRow[] {
  const rows: SplitRow[] = [];
  let deletions: DiffLine[] = [];
  let additions: DiffLine[] = [];
  const closeBlock = () => {
    const height = Math.max(deletions.length, additions.length);
    for (let index = 0; index < height; index++)
      rows.push({
        old: deletions[index] ?? null,
        new: additions[index] ?? null,
      });
    deletions = [];
    additions = [];
  };
  for (const line of lines) {
    if (line.kind === "context") {
      closeBlock();
      rows.push({ old: line, new: line });
    } else if (line.kind === "deletion") deletions.push(line);
    else additions.push(line);
  }
  closeBlock();
  return rows;
}
