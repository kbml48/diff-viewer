import { render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Commit } from "./api/types.ts";
import { CommitList, FileCommits } from "./Commits.tsx";

// Oldest first, as the API sends them.
const commits: Commit[] = [
  {
    sha: "1111111111aaaa",
    title: "feat(web): add the list",
    body: "Why the list.\n\nSecond paragraph.",
    trailers: [
      { key: "Co-authored-by", value: "someone" },
      { key: "Risk", value: "web/src/a.ts is untested" },
      { key: "risk", value: "lower-case key" },
    ],
    files: [
      { path: "web/src/a.ts", additions: 12, deletions: 3 },
      { path: "README.md", additions: 1, deletions: 0 },
    ],
  },
  {
    sha: "2222222222bbbb",
    title: "fix: <b>escape</b> the title",
    body: "<i>body</i>",
    trailers: [{ key: "Note", value: "<u>value</u>" }],
    files: [
      { path: "web/src/a.ts", additions: 2, deletions: 2 },
      { path: "<s>path</s>", additions: 0, deletions: 0 },
    ],
  },
];

describe("CommitList", () => {
  it("lists the commits in the API order with title, body and trailers", () => {
    render(<CommitList commits={commits} onOpenFile={vi.fn()} />);

    const items = within(screen.getByRole("list", { name: "Commits" }))
      .getAllByRole("heading", { level: 3 })
      .map((heading) => heading.textContent);
    expect(items).toEqual([
      "1111111 feat(web): add the list",
      "2222222 fix: <b>escape</b> the title",
    ]);
    expect(screen.getByText(/Why the list\./).textContent).toBe(
      "Why the list.\n\nSecond paragraph.",
    );
    expect(screen.getByText("someone")).toBeInTheDocument();
  });

  it("highlights the Risk trailers only", () => {
    render(<CommitList commits={commits} onOpenFile={vi.fn()} />);

    expect(
      screen.getByText("web/src/a.ts is untested").parentElement,
    ).toHaveClass("trailer--risk");
    expect(screen.getByText("lower-case key").parentElement).toHaveClass(
      "trailer--risk",
    );
    expect(screen.getByText("someone").parentElement).not.toHaveClass(
      "trailer--risk",
    );
  });

  it("renders messages as text, never as HTML", () => {
    const { container } = render(
      <CommitList commits={commits} onOpenFile={vi.fn()} />,
    );

    expect(container.querySelector("b, i, u, s")).toBeNull();
    expect(screen.getByText("<i>body</i>")).toBeInTheDocument();
    expect(screen.getByText("<u>value</u>")).toBeInTheDocument();
    expect(screen.getByText("<s>path</s>")).toBeInTheDocument();
  });

  it("opens a touched file when it is clicked", () => {
    const onOpenFile = vi.fn();
    render(<CommitList commits={commits} onOpenFile={onOpenFile} />);

    screen.getByRole("button", { name: "README.md +1 −0" }).click();

    expect(onOpenFile).toHaveBeenCalledExactlyOnceWith("README.md");
  });

  it("shows no file list for a commit without files", () => {
    render(
      <CommitList
        commits={[
          {
            sha: "3333333",
            title: "chore: empty",
            body: "",
            trailers: [],
            files: [],
          },
        ]}
        onOpenFile={vi.fn()}
      />,
    );

    expect(
      screen.queryByRole("list", { name: "Files changed" }),
    ).not.toBeInTheDocument();
  });

  it("says when the branch has no commits", () => {
    render(<CommitList commits={[]} onOpenFile={vi.fn()} />);

    expect(screen.getByText("No commits on this branch.")).toBeInTheDocument();
  });
});

describe("FileCommits", () => {
  it("lists the commits that touch the file, oldest first", () => {
    render(<FileCommits commits={commits} path="web/src/a.ts" />);

    const section = screen.getByRole("region", {
      name: "Commits touching web/src/a.ts",
    });
    expect(
      within(section)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      "1111111 feat(web): add the list",
      "2222222 fix: <b>escape</b> the title",
    ]);
  });

  it("leaves out the commits that do not touch the file", () => {
    render(<FileCommits commits={commits} path="README.md" />);

    expect(screen.getAllByRole("listitem")).toHaveLength(1);
    expect(screen.queryByText(/escape/)).toBeNull();
  });

  it("says when no commit touches the file", () => {
    render(<FileCommits commits={commits} path="other.ts" />);

    expect(
      screen.getByText("No commit of the branch touches this file."),
    ).toBeInTheDocument();
  });
});
