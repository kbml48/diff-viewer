import { render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Finding, Summary } from "./api/types.ts";
import { App } from "./App.tsx";

const finding = (
  severity: Finding["severity"],
  message: string,
  path: string | null = null,
): Finding => ({ severity, message, path });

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
  files: [],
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

async function renderLoaded(body: Summary) {
  serve(Response.json(body));
  render(<App />);
  return screen.findByRole("banner");
}

afterEach(() => {
  vi.unstubAllGlobals();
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
    expect(alerts.map((alert) => alert.className)).toEqual([
      "alert alert--strongWarning",
      "alert alert--failure",
      "alert alert--warning",
      "alert alert--warning",
    ]);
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
    expect(screen.queryByRole("list")).not.toBeInTheDocument();
  });

  it("leaves the volume out when its details are missing or malformed", async () => {
    const banner = await renderLoaded({
      ...summary,
      analyses: [{ id: "volume", findings: [], details: { volume: "21" } }],
    });

    expect(within(banner).queryByText(/changed line/)).not.toBeInTheDocument();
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
