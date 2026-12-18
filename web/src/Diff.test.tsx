import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { DiffLine, FileDiff } from "./api/types.ts";
import { Diff } from "./Diff.tsx";
import { setNarrowScreen } from "./test-setup.ts";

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

const LAYOUT_KEY = "diffview.diffLayout";
const toggle = () => screen.getByRole("button", { name: "Side by side" });
const rowTexts = () => screen.getAllByRole("row").map((row) => row.textContent);

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  localStorage.clear();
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

  it.each(["unified", "split"])(
    "shows no table for a binary file or a file only renamed (%s)",
    async (layout) => {
      localStorage.setItem(LAYOUT_KEY, layout);
      const binary = { ...diff, isBinary: true, oldPath: "old.ts", hunks: [] };
      const page = await renderDiff(binary);
      expect(screen.getByText(/Binary file/)).toBeInTheDocument();
      expect(screen.getByText("old.ts")).toBeInTheDocument();
      page.unmount();

      await renderDiff({ ...diff, hunks: [] });
      expect(screen.getByText(/No line changed/)).toBeInTheDocument();
      expect(screen.queryByText(/Renamed from/)).not.toBeInTheDocument();
      expect(screen.queryByRole("table")).not.toBeInTheDocument();
    },
  );

  it("shows the split view in two aligned columns", async () => {
    await renderDiff(diff);
    fireEvent.click(toggle());

    expect(toggle()).toHaveAttribute("aria-pressed", "true");
    expect(rowTexts()).toEqual([
      "@@ -1,2 +1,2 @@",
      "1  context1  context",
      "2−deleted  deletion2+added  addition (no newline at end of file)",
      "@@ -9 +9 @@ f()",
    ]);
    const classes = screen
      .getAllByRole("row")
      .map((row) => [...row.querySelectorAll("td")].map((td) => td.className));
    expect(classes[2]).toEqual([
      "number",
      "line--deletion",
      "number",
      "line--addition",
    ]);
    expect(screen.getAllByRole("cell")[0]).toHaveAttribute("colspan", "4");
  });

  it("leaves the new side empty beside a deletion alone", async () => {
    localStorage.setItem(LAYOUT_KEY, "split");
    const lines = [line("deletion", 4, null)];
    await renderDiff({ ...diff, hunks: [{ header: "@@ -4 +3,0 @@", lines }] });
    const cells = screen.getAllByRole("row")[1]?.querySelectorAll("td") ?? [];
    expect(
      [...cells].map((cell) => [cell.className, cell.textContent]),
    ).toEqual([
      ["number", "4"],
      ["line--deletion", "−deleted  deletion"],
      ["number empty", ""],
      ["empty", ""],
    ]);
  });

  it("renders the lines as text in the split view", async () => {
    localStorage.setItem(LAYOUT_KEY, "split");
    const html = "<b>x</b>";
    await renderDiff({
      ...diff,
      hunks: [
        {
          header: `@@ ${html} @@`,
          lines: [{ ...line("deletion", 1, null), text: html }],
        },
      ],
    });
    expect(screen.getByText(`@@ ${html} @@`)).toBeInTheDocument();
    expect(rowTexts()[1]).toBe(`1−deleted ${html}`);
    expect(document.querySelector("b")).toBeNull();
  });

  it("shows the unified view unless the split view was chosen", async () => {
    for (const stored of [null, "sideways"]) {
      if (stored) localStorage.setItem(LAYOUT_KEY, stored);
      const page = await renderDiff(diff);
      expect(toggle()).toHaveAttribute("aria-pressed", "false");
      expect(rowTexts()).toHaveLength(5);
      page.unmount();
    }

    const broken = () => {
      throw new Error("storage disabled");
    };
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(broken);
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(broken);
    await renderDiff(diff);
    expect(rowTexts()).toHaveLength(5);
    fireEvent.click(toggle()); // the choice still applies to this file
    expect(rowTexts()).toHaveLength(4);
  });

  it("remembers the split view across files", async () => {
    const page = await renderDiff(diff);
    fireEvent.click(toggle());
    expect(localStorage.getItem(LAYOUT_KEY)).toBe("split");
    page.unmount();

    await renderDiff(diff);
    expect(toggle()).toHaveAttribute("aria-pressed", "true");
    expect(rowTexts()).toHaveLength(4);
    fireEvent.click(toggle());
    expect(localStorage.getItem(LAYOUT_KEY)).toBe("unified");
    expect(rowTexts()).toHaveLength(5);
  });

  it("shows only the unified view on a narrow screen", async () => {
    localStorage.setItem(LAYOUT_KEY, "split");
    setNarrowScreen(true);
    await renderDiff(diff);

    expect(
      screen.queryByRole("button", { name: "Side by side" }),
    ).not.toBeInTheDocument();
    expect(rowTexts()).toHaveLength(5);
    expect(screen.getAllByRole("cell")[0]).toHaveAttribute("colspan", "3");
  });

  it("restores the split view when the screen widens", async () => {
    localStorage.setItem(LAYOUT_KEY, "split");
    await renderDiff(diff);
    expect(rowTexts()).toHaveLength(4);

    setNarrowScreen(true);
    expect(rowTexts()).toHaveLength(5);
    expect(localStorage.getItem(LAYOUT_KEY)).toBe("split");

    setNarrowScreen(false);
    expect(toggle()).toHaveAttribute("aria-pressed", "true");
    expect(rowTexts()).toHaveLength(4);
  });

  it("moves between hunks in the split view", async () => {
    localStorage.setItem(LAYOUT_KEY, "split");
    await renderDiff(diff);
    const [first, , , second] = screen.getAllByRole("row");
    fireEvent.click(screen.getByRole("button", { name: /Next hunk/ }));
    expect(first).toHaveFocus();
    press("n");
    expect(second).toHaveFocus();
    fireEvent.click(screen.getByRole("button", { name: /Previous hunk/ }));
    expect(first).toHaveFocus();
    press("n");
    press("p");
    expect(first).toHaveFocus();
  });

  it.each(["unified", "split"])(
    "says when the diff cannot be loaded (%s)",
    async (layout) => {
      localStorage.setItem(LAYOUT_KEY, layout);
      await renderDiff(new Response(null, { status: 500 }));
      expect(screen.getByRole("alert")).toHaveTextContent("answered 500");
    },
  );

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
