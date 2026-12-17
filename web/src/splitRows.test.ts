import { describe, expect, it } from "vitest";
import type { DiffLine } from "./api/types.ts";
import { splitRows } from "./splitRows.ts";

let next = 0;
const line = (kind: DiffLine["kind"]): DiffLine => ({
  kind,
  oldNumber: kind === "addition" ? null : ++next,
  newNumber: kind === "deletion" ? null : next + 100,
  text: `${kind} ${String(next)}`,
  noNewlineAtEnd: false,
});

const [c1, d1, d2, d3, a1, c2, a2, a3, c3, d4] = [
  line("context"),
  line("deletion"),
  line("deletion"),
  line("deletion"),
  line("addition"),
  line("context"),
  line("addition"),
  line("addition"),
  line("context"),
  line("deletion"),
];
const lines = [c1, d1, d2, d3, a1, c2, a2, a3, c3, d4];

describe("splitRows", () => {
  it("keeps every line once, in order, on its side", () => {
    const rows = splitRows(lines);
    const left = rows.flatMap((row) => (row.old ? [row.old] : []));
    const right = rows.flatMap((row) => (row.new ? [row.new] : []));
    expect(left).toEqual(lines.filter((l) => l.kind !== "addition"));
    expect(right).toEqual(lines.filter((l) => l.kind !== "deletion"));
  });

  it("puts a context line on both sides of one row", () => {
    const rows = splitRows(lines);
    for (const context of [c1, c2, c3])
      expect(
        rows.filter((row) => row.old === context || row.new === context),
      ).toEqual([{ old: context, new: context }]);
  });

  it("pairs deletions with additions and pads the shorter side", () => {
    expect(splitRows(lines)).toEqual([
      { old: c1, new: c1 },
      { old: d1, new: a1 },
      { old: d2, new: null },
      { old: d3, new: null },
      { old: c2, new: c2 },
      { old: null, new: a2 },
      { old: null, new: a3 },
      { old: c3, new: c3 },
      { old: d4, new: null },
    ]);
    expect(splitRows([])).toEqual([]);
  });
});
