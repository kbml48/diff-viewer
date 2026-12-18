import { fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { ChangedFile, Finding, Summary } from "./api/types.ts";
import { App } from "./App.tsx";
import { setNarrowScreen } from "./test-setup.ts";

const finding = (
  severity: Finding["severity"],
  message: string,
  path: string | null = null,
): Finding => ({ severity, message, path });

const file = (
  path: string,
  status: ChangedFile["status"] = "modified",
): ChangedFile => ({
  path,
  oldPath: null,
  status,
  additions: 3,
  deletions: 1,
  isBinary: false,
});

// Findings in registry order, as the API sends them: the view reorders them by severity.
const summary: Summary = {
  range: {
    branch: "feat/x",
    branchSha: "b",
    base: "origin/main",
    baseSha: "a",
    mergeBase: "a",
  },
  verdict: "fail",
  files: [
    file("src/a.ts"),
    file("Dockerfile", "added"),
    file("AGENTS.md"),
    file("package.json"),
    { ...file("README.md", "deleted"), isBinary: true },
  ],
  analyses: [
    {
      id: "flagged-files",
      findings: [
        finding("warning", "critical point", "package.json"),
        finding("strongWarning", "control file", "AGENTS.md"),
        finding("warning", "critical point", "Dockerfile"),
      ],
      details: null,
    },
    {
      id: "readability",
      findings: [finding("failure", "no body")],
      details: null,
    },
    {
      id: "volume",
      findings: [finding("info", "21 changed lines: comfortable review")],
      details: { volume: 21, band: "green" },
    },
  ],
};

function serve(response: Response) {
  vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response));
}

// /api/diff answers the same binary diff for every file: the Diff tests cover its content.
async function renderLoaded(body: Summary) {
  const diff = { isBinary: true, hunks: [] };
  vi.stubGlobal(
    "fetch",
    vi.fn((url: string) =>
      Promise.resolve(Response.json(url === "/api/summary" ? body : diff)),
    ),
  );
  render(<App />);
  return screen.findByRole("banner");
}

// Below 768 px the view only changes its layout. jsdom applies no CSS, so running the same test on both
// screens checks what the components render: no file, alert or tab is dropped or reordered by them.
function onBothScreens(name: string, test: () => Promise<void>) {
  it(`${name} (wide screen)`, test);
  it(`${name} (narrow screen)`, async () => {
    setNarrowScreen(true);
    await test();
  });
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.history.replaceState(null, "", "/");
});

describe("App", () => {
  it("shows the range, the verdict and the volume in the banner", async () => {
    const banner = await renderLoaded(summary);

    expect(within(banner).getByRole("heading", { level: 1 })).toHaveTextContent(
      "feat/x vs origin/main",
    );
    expect(within(banner).getByText("Fail")).toHaveClass("verdict--fail");
    expect(within(banner).getByText("21 changed lines")).toHaveClass(
      "volume--green",
    );
    expect(fetch).toHaveBeenCalledWith("/api/summary");
  });

  it("shows the alerts by severity, without the informative findings", async () => {
    await renderLoaded(summary);

    const alerts = within(
      screen.getByRole("list", { name: "Alerts" }),
    ).getAllByRole("listitem");
    expect(alerts.map((alert) => alert.textContent)).toEqual([
      "Strong warningAGENTS.mdcontrol file",
      "Failureno body",
      "Warningpackage.jsoncritical point",
      "WarningDockerfilecritical point",
    ]);
    expect(alerts[0]).toHaveClass("alert--strongWarning");
    expect(alerts[1]).toHaveClass("alert--failure");
  });

  it("shows a passing branch without alerts", async () => {
    const volume = { volume: 1, band: "green" };
    const banner = await renderLoaded({
      ...summary,
      verdict: "pass",
      analyses: [{ id: "volume", findings: [], details: volume }],
    });

    expect(within(banner).getByText("Pass")).toHaveClass("verdict--pass");
    expect(within(banner).getByText("1 changed line")).toBeInTheDocument();
    expect(
      screen.queryByRole("list", { name: "Alerts" }),
    ).not.toBeInTheDocument();
  });

  it("shows the contract in the Contract tab", async () => {
    const contract = { reportPresent: false, agent: null, steps: [] };
    await renderLoaded({
      ...summary,
      analyses: [{ id: "contract", findings: [], details: contract }],
    });
    fireEvent.click(screen.getByRole("tab", { name: "Contract" }));

    expect(
      screen.getByRole("heading", { level: 2, name: "Contract" }),
    ).toBeInTheDocument();
  });

  it.each([null, { volume: "21" }])(
    "leaves the volume out when its details are %j",
    async (details) => {
      const banner = await renderLoaded({
        ...summary,
        analyses: [{ id: "volume", findings: [], details }],
      });

      expect(
        within(banner).queryByText(/changed line/),
      ).not.toBeInTheDocument();
    },
  );

  async function listsFlaggedFilesFirst() {
    const split = [
      finding("failure", "too big", "Dockerfile"),
      finding("info", "informative", "README.md"),
    ];
    await renderLoaded({
      ...summary,
      analyses: [
        ...summary.analyses,
        { id: "split", findings: split, details: null },
      ],
    });

    const list = screen.getByRole("list", { name: "Files" });
    expect(
      within(list)
        .getAllByRole("button")
        .map((f) => f.textContent),
    ).toEqual([
      "Mmodified AGENTS.md+3 −1Strong warning",
      "Aadded Dockerfile+3 −1Failure",
      "Mmodified package.json+3 −1Warning",
      "Mmodified src/a.ts+3 −1",
      "Ddeleted README.mdbinary",
    ]);
    expect(within(list).getByText("Failure")).toHaveClass("alert--failure");
    expect(screen.getByTitle("added")).toHaveAttribute("aria-hidden", "true");
    expect(
      within(list).getByRole("button", { name: /^added\s*Dockerfile/ }),
    ).toBeInTheDocument();
    expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual([
      "Strong warning: AGENTS.md",
      "Failure: Dockerfile",
      "Warning: package.json",
      "src/a.ts",
      "README.md",
    ]);
  }
  onBothScreens(
    "lists the flagged files first, by their strongest alert, the others in Git order",
    listsFlaggedFilesFirst,
  );

  async function sharesSelectedFile() {
    await renderLoaded(summary);
    const diff = screen.getByRole("tabpanel", { name: "Diff" });
    const picker = screen.getByRole("combobox", { name: "File" });
    const button = (name: string) =>
      screen.getByRole("button", { name: new RegExp(name) });

    expect(within(diff).getByRole("heading")).toHaveTextContent("AGENTS.md");
    expect(button("AGENTS.md")).toHaveAttribute("aria-current", "true");

    fireEvent.click(button("README.md"));
    expect(within(diff).getByRole("heading")).toHaveTextContent("README.md");
    expect(picker).toHaveValue("README.md");
    expect(button("AGENTS.md")).toHaveAttribute("aria-current", "false");

    fireEvent.change(picker, { target: { value: "src/a.ts" } });
    expect(within(diff).getByRole("heading")).toHaveTextContent("src/a.ts");
  }
  onBothScreens(
    "shares the selected file between the list, the picker and the Diff tab",
    sharesSelectedFile,
  );

  it("reflects the selected file in the URL and follows the Back button", async () => {
    window.history.replaceState(null, "", "/?file=src%2Fa.ts");
    await renderLoaded(summary);
    const diff = screen.getByRole("tabpanel", { name: "Diff" });

    expect(within(diff).getByRole("heading")).toHaveTextContent("src/a.ts");
    fireEvent.click(screen.getByRole("button", { name: /README\.md/ }));
    expect(window.location.search).toBe("?file=README.md");
    window.history.back();
    const back = await within(diff).findByRole("heading", { name: "src/a.ts" });
    expect(back).toBeInTheDocument();
  });

  it("moves between the files of the list and ignores a URL outside the review", async () => {
    window.history.replaceState(null, "", "/?file=elsewhere.ts");
    await renderLoaded(summary);
    const picker = screen.getByRole("combobox", { name: "File" });
    const button = (name: RegExp) => screen.getByRole("button", { name });

    expect(picker).toHaveValue("AGENTS.md");
    expect(button(/Previous file/)).toBeDisabled();
    fireEvent.click(button(/Next file/));
    fireEvent.keyDown(document.body, { key: "]" });
    fireEvent.keyDown(document.body, { key: "[" });
    expect(picker).toHaveValue("Dockerfile");
    fireEvent.change(picker, { target: { value: "README.md" } });
    expect(button(/Next file/)).toBeDisabled();
  });

  it("says when no file changed", async () => {
    await renderLoaded({ ...summary, files: [] });

    expect(screen.getByText("No file changed.")).toBeInTheDocument();
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    expect(screen.getByRole("tabpanel")).toBeEmptyDOMElement();
  });

  it("switches the tabs by click and by keyboard", async () => {
    await renderLoaded(summary);
    const tab = (name: string) => screen.getByRole("tab", { name });

    expect(screen.getAllByRole("tab").map((t) => t.textContent)).toEqual([
      "Diff",
      "Commits",
      "Contract",
    ]);
    expect(tab("Commits")).toHaveAttribute("tabindex", "-1");
    fireEvent.click(tab("Contract"));
    expect(tab("Contract")).toHaveFocus();
    expect(screen.getByRole("tabpanel").id).toBe("panel-contract");

    const keys: [string, string][] = [
      ["ArrowRight", "Diff"],
      ["ArrowRight", "Commits"],
      ["ArrowLeft", "Diff"],
      ["ArrowLeft", "Contract"],
      ["Home", "Diff"],
      ["End", "Contract"],
      ["a", "Contract"],
    ];
    for (const [key, name] of keys) {
      fireEvent.keyDown(screen.getByRole("tablist"), { key });
      expect(tab(name)).toHaveFocus();
      expect(tab(name)).toHaveAttribute("aria-selected", "true");
      expect(tab(name)).toHaveAttribute("tabindex", "0");
    }
  });

  it("says when the summary cannot be loaded", async () => {
    serve(new Response(null, { status: 500 }));
    render(<App />);

    expect(screen.getByText("Loading the review…")).toBeInTheDocument();
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "GET /api/summary answered 500",
    );
  });
});
