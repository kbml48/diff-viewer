import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Summary } from "./api/types.ts";
import { Contract } from "./Contract.tsx";

const step = (name: string, status: string, fields: object = {}) => ({
  name,
  status,
  skipReason: null,
  command: null,
  durationMs: null,
  log: null,
  summary: null,
  ...fields,
});

const summaryWith = (details: unknown): Summary => ({
  range: {
    branch: "feat/x",
    branchSha: "0123abc",
    base: "origin/main",
    baseSha: "a",
    mergeBase: "a",
  },
  verdict: "fail",
  files: [],
  analyses: [{ id: "contract", findings: [], details }],
});

function renderContract(details: unknown) {
  render(<Contract summary={summaryWith(details)} />);
  return screen.queryAllByRole("listitem").map((item) => item.textContent);
}

describe("Contract", () => {
  it("shows every step as missing when there is no report", () => {
    const steps = renderContract({
      reportPresent: false,
      agent: null,
      steps: [step("format", "missing"), step("build", "missing")],
    });

    expect(screen.getByText(/No execution report/)).toHaveTextContent(
      "No execution report for 0123abc",
    );
    expect(steps).toEqual(["format Missing", "build Missing"]);
    expect(screen.queryByRole("definition")).not.toBeInTheDocument();
  });

  it("shows a complete report with its informative fields as plain text", () => {
    const steps = renderContract({
      reportPresent: true,
      agent: "claude",
      steps: [
        step("test", "ok", {
          command: "scripts/check test",
          durationMs: 1234.5,
          log: "line 1\n<b>line 2</b>",
        }),
        step("code-review", "ok", { summary: "<i>verdict ok</i>" }),
      ],
    });

    expect(screen.getByText(/Execution report/)).toHaveTextContent(
      "Execution report for 0123abc, written by claude",
    );
    expect(steps).toEqual([
      "test OKCommandscripts/check testDuration1234.5 msLogline 1\n<b>line 2</b>",
      "code-review OKSummary<i>verdict ok</i>",
    ]);
    expect(screen.getByText("scripts/check test").tagName).toBe("CODE");
    expect(document.querySelector("b, i")).toBeNull();
  });

  it("says when the report is invalid or about another commit", () => {
    renderContract({
      reportPresent: true,
      agent: null,
      steps: [step("format", "missing")],
    });

    expect(screen.getByText(/execution report/)).toHaveTextContent(
      "Unusable execution report (see the alerts) for 0123abc",
    );
  });

  it("shows a skipped step with its reason", () => {
    const steps = renderContract({
      reportPresent: true,
      agent: "claude",
      steps: [
        step("security-scan", "skip", { skipReason: "no network" }),
        step("code-review", "missing"),
      ],
    });

    expect(steps).toEqual([
      "security-scan Skipped: no network",
      "code-review Missing",
    ]);
    const list = screen.getByRole("list", { name: "Contract steps" });
    expect(within(list).getAllByRole("listitem")[1]).toHaveClass(
      "step--missing",
    );
  });

  it.each([
    null,
    { reportPresent: "yes", agent: null, steps: [] },
    { reportPresent: true, agent: 1, steps: [] },
    { reportPresent: true, agent: null, steps: {} },
    { reportPresent: true, agent: null, steps: [step("format", "toString")] },
    {
      reportPresent: true,
      agent: null,
      steps: [step("format", "ok", { log: 1 })],
    },
    {
      reportPresent: true,
      agent: null,
      steps: [step("format", "ok", { durationMs: "1" })],
    },
    {
      reportPresent: true,
      agent: null,
      steps: [{ ...step("format", "ok"), name: 1 }],
    },
    { reportPresent: true, agent: null, steps: [null] },
  ])("shows nothing when the details are %j", (details) => {
    const { container } = render(<Contract summary={summaryWith(details)} />);

    expect(container).toBeEmptyDOMElement();
  });

  it("shows nothing without a contract analysis", () => {
    const { container } = render(
      <Contract summary={{ ...summaryWith(null), analyses: [] }} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});
