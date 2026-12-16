import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { DiffLine, FileDiff } from "./api/types.ts";
import { Diff } from "./Diff.tsx";

const line = (kind: DiffLine["kind"], old: number | null, now: number | null) =>
  ({ kind, oldNumber: old, newNumber: now, text: ` ${kind}` }) as DiffLine;

const diff: FileDiff = {
  path: "a b&c.ts",
  oldPath: null,
  status: "modified",
  isBinary: false,
  hunks: [
    {
      header: "@@ -1,2 +1,2 @@",
      lines: [
        line("context", 1, 1),
        line("deletion", 2, null),
        { ...line("addition", null, 2), noNewlineAtEnd: true },
      ],
    },
    { header: "@@ -9 +9 @@ f()", lines: [] },
  ],
};

async function renderDiff(body: FileDiff | Response) {
  const response = body instanceof Response ? body : Response.json(body);
  vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response));
  const files = { onPreviousFile: undefined, onNextFile: undefined };
  const page = render(<Diff path={diff.path} {...files} />);
  await waitFor(() => {
    expect(screen.queryByText(/Loading/)).not.toBeInTheDocument();
  });
  return page;
}

const press = (key: string, init = {}) =>
  fireEvent.keyDown(document.body, { key, ...init });

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("Diff", () => {
  it("shows each line with its old and new numbers and its kind", async () => {
    await renderDiff(diff);

    expect(fetch).toHaveBeenCalledWith("/api/diff?path=a%20b%26c.ts");
    const rows = screen.getAllByRole("row");
    expect(rows.map((row) => row.textContent)).toEqual([
      "@@ -1,2 +1,2 @@",
      "11  context",
      "2−deleted  deletion",
      "2+added  addition (no newline at end of file)",
      "@@ -9 +9 @@ f()",
    ]);
    expect(rows[2]).toHaveClass("line--deletion");
    expect(rows[3]).toHaveClass("line--addition");
  });

  it("shows no table for a binary file or a file only renamed", async () => {
    const binary = { ...diff, isBinary: true, oldPath: "old.ts", hunks: [] };
    const page = await renderDiff(binary);
    expect(screen.getByText(/Binary file/)).toBeInTheDocument();
    expect(screen.getByText("old.ts")).toBeInTheDocument();
    page.unmount();

    await renderDiff({ ...diff, hunks: [] });
    expect(screen.getByText(/No line changed/)).toBeInTheDocument();
    expect(screen.queryByText(/Renamed from/)).not.toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("says when the diff cannot be loaded", async () => {
    await renderDiff(new Response(null, { status: 500 }));
    expect(screen.getByRole("alert")).toHaveTextContent("answered 500");
  });

  it("moves between hunks by button and by key", async () => {
    const page = await renderDiff(diff);
    const [first, , , , second] = screen.getAllByRole("row");
    const previous = screen.getByRole("button", { name: /Previous hunk/ });
    expect(previous).toBeDisabled();
    fireEvent.click(screen.getByRole("button", { name: /Next hunk/ }));
    expect(first).toHaveFocus();
    for (const [key, row] of Object.entries({ n: second, p: first })) {
      press(key);
      press(key); // the second press stays on the last or first hunk
      expect(row).toHaveFocus();
    }

    // Ignored: a key typed in a field, with a modifier or while the tab is hidden.
    const field = document.body.appendChild(document.createElement("input"));
    fireEvent.keyDown(field, { key: "n" });
    press("n", { ctrlKey: true });
    page.container.hidden = true;
    press("n");
    expect(first).toHaveFocus();
    field.remove();
  });
});
