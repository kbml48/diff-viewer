import { useEffect, useRef, useState } from "react";
import { fetchDiff } from "./api/client.ts";
import type { DiffLine, DiffLineKind, FileDiff } from "./api/types.ts";
import { useNarrowScreen } from "./narrow.ts";
import { splitRows } from "./splitRows.ts";

type Load =
  | { state: "loading" }
  | { state: "loaded"; diff: FileDiff }
  | { state: "failed"; message: string };

// The marker is for the eye; screen readers get the word, so colour is never the only signal.
const KINDS: Record<DiffLineKind, [marker: string, word: string]> = {
  context: [" ", ""],
  addition: ["+", "added "],
  deletion: ["−", "deleted "],
};

type Action = (() => void) | undefined; // undefined: nowhere to go, the button is disabled

// The layout is remembered in the browser. Unified is the default: an unknown value or a storage that
// throws (disabled, private mode) falls back to it; a failed write only forgets the choice.
type Layout = "unified" | "split";
const LAYOUT_KEY = "diffview.diffLayout";
function readLayout(): Layout {
  try {
    return localStorage.getItem(LAYOUT_KEY) === "split" ? "split" : "unified";
  } catch {
    return "unified";
  }
}
function writeLayout(layout: Layout) {
  try {
    localStorage.setItem(LAYOUT_KEY, layout);
  } catch {
    // the choice still applies to this file
  }
}

// The content of a line cell, shared by both layouts.
function LineContent({ line }: { line: DiffLine }) {
  return (
    <>
      <span aria-hidden="true">{KINDS[line.kind][0]}</span>
      <span className="sr-only">{KINDS[line.kind][1]}</span>
      {line.text}
      {line.noNewlineAtEnd && <small> (no newline at end of file)</small>}
    </>
  );
}

// One side of a split row: its line number and its line, or two empty cells.
function SplitSide({
  line,
  side,
}: {
  line: DiffLine | null;
  side: "old" | "new";
}) {
  if (!line)
    return (
      <>
        <td className="number empty" />
        <td className="empty" />
      </>
    );
  return (
    <>
      <td className="number">
        {side === "old" ? line.oldNumber : line.newNumber}
      </td>
      <td className={`line--${line.kind}`}>
        <LineContent line={line} />
      </td>
    </>
  );
}

// Content of the Diff tab: the diff of one file, unified or side by side, read from /api/diff. The page keys it by path,
// so a new file starts again from "loading" and from no current hunk. Diff lines are repository
// content: rendered as text, never as HTML; no syntax highlighting in V1.
export function Diff(props: {
  path: string;
  onPreviousFile: Action;
  onNextFile: Action;
}) {
  const { path } = props;
  const [load, setLoad] = useState<Load>({ state: "loading" });
  const [hunk, setHunk] = useState(-1); // none yet: "Next hunk" goes to the first one
  const [layout, setLayout] = useState(readLayout);
  // A phone has no room for two columns: the unified view is forced, but the stored choice is kept
  // for when the screen widens again.
  const narrow = useNarrowScreen();
  const split = layout === "split" && !narrow;
  const root = useRef<HTMLDivElement>(null);
  const hunkHeaders = useRef<(HTMLTableRowElement | null)[]>([]);

  // No stale answer to discard: another path is another instance, and React ignores the state set
  // by an unmounted one.
  useEffect(() => {
    fetchDiff(path).then(
      (diff) => {
        setLoad({ state: "loaded", diff });
      },
      (error: unknown) => {
        setLoad({ state: "failed", message: String(error) });
      },
    );
  }, [path]);

  // Focusing the header scrolls it into view and moves screen readers there.
  useEffect(() => {
    if (hunk >= 0) hunkHeaders.current[hunk]?.focus();
  }, [hunk]);
  const hunkAt = (index: number): Action =>
    load.state === "loaded" && index >= 0 && index < load.diff.hunks.length
      ? () => {
          setHunk(index);
        }
      : undefined;

  // The keys follow Gerrit: [ and ] move between files, n and p between hunks.
  const buttons: [key: string, label: string, action: Action][] = [
    ["[", "Previous file", props.onPreviousFile],
    ["]", "Next file", props.onNextFile],
    ["p", "Previous hunk", hunkAt(hunk - 1)],
    ["n", "Next hunk", hunkAt(hunk + 1)],
  ];
  // Registered again at each render, so that the keys run the actions of the buttons shown. They act
  // only while the Diff tab is shown (its panel is hidden otherwise), never with a modifier, nor while
  // typing in a field or choosing in the file picker.
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const { target } = event;
      if (root.current?.closest("[hidden]") !== null) return;
      if (event.ctrlKey || event.metaKey || event.altKey) return;
      if (target instanceof Element && target.closest("input, select")) return;
      const action = buttons.find(([key]) => key === event.key)?.[2];
      if (!action) return;
      event.preventDefault();
      action();
    };
    document.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("keydown", onKeyDown);
    };
  });

  return (
    <div ref={root}>
      <h2 className="ref">{path}</h2>
      <div className="diff-nav">
        {buttons.map(([key, label, action]) => (
          <button
            key={key}
            type="button"
            aria-keyshortcuts={key}
            disabled={!action}
            onClick={action}
          >
            {label} <kbd aria-hidden="true">{key}</kbd>
          </button>
        ))}
        {!narrow && (
          <button
            type="button"
            aria-pressed={split}
            onClick={() => {
              const chosen = split ? "unified" : "split";
              writeLayout(chosen);
              setLayout(chosen);
            }}
          >
            Side by side
          </button>
        )}
      </div>
      {load.state === "loading" && <p>Loading the diff…</p>}
      {load.state === "failed" && (
        <p role="alert">Cannot load the diff of this file ({load.message}).</p>
      )}
      {load.state === "loaded" && load.diff.oldPath && (
        <p>
          Renamed from <code>{load.diff.oldPath}</code>
        </p>
      )}
      {load.state === "loaded" &&
        (load.diff.isBinary ? (
          <p>Binary file: its content is not shown.</p>
        ) : load.diff.hunks.length === 0 ? (
          <p>No line changed: the file was only renamed or its mode changed.</p>
        ) : (
          <table
            className={split ? "diff diff--split" : "diff"}
            aria-label={`Diff of ${path}`}
          >
            {split && (
              <colgroup>
                <col className="number-column" />
                <col />
                <col className="number-column" />
                <col />
              </colgroup>
            )}
            {load.diff.hunks.map((hunk, index) => (
              <tbody key={index}>
                <tr
                  className="hunk"
                  tabIndex={-1}
                  ref={(row) => {
                    hunkHeaders.current[index] = row;
                  }}
                >
                  <td colSpan={split ? 4 : 3}>{hunk.header}</td>
                </tr>
                {split
                  ? splitRows(hunk.lines).map((row, rowIndex) => (
                      <tr key={rowIndex}>
                        <SplitSide line={row.old} side="old" />
                        <SplitSide line={row.new} side="new" />
                      </tr>
                    ))
                  : hunk.lines.map((line, lineIndex) => (
                      <tr key={lineIndex} className={`line--${line.kind}`}>
                        <td className="number">{line.oldNumber}</td>
                        <td className="number">{line.newNumber}</td>
                        <td>
                          <LineContent line={line} />
                        </td>
                      </tr>
                    ))}
              </tbody>
            ))}
          </table>
        ))}
    </div>
  );
}
