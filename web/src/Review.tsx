import { useEffect, useState } from "react";
import {
  SEVERITIES,
  type ChangeStatus,
  type ChangedFile,
  type Finding,
  type Severity,
  type Summary,
} from "./api/types.ts";
import { Contract } from "./Contract.tsx";
import { Diff } from "./Diff.tsx";
import { Tabs } from "./Tabs.tsx";

const SEVERITY_LABELS: Record<Severity, string> = {
  strongWarning: "Strong warning",
  failure: "Failure",
  warning: "Warning",
  info: "Info",
};

const rank = (severity: Severity) => SEVERITIES.indexOf(severity);

// Alerts are every finding but the informative ones, the most severe first; the sort is stable, so
// findings of the same severity keep the order of the API.
function alertsOf(summary: Summary): Finding[] {
  return summary.analyses
    .flatMap((analysis) => analysis.findings)
    .filter((finding) => finding.severity !== "info")
    .sort((a, b) => rank(a.severity) - rank(b.severity));
}

type ListedFile = ChangedFile & { flag: Severity | null };

// Flagged files (cited by an alert) first, by their strongest alert, then the others; the sort is
// stable, so files of the same rank keep Git's order.
function filesOf(summary: Summary, alerts: Finding[]): ListedFile[] {
  const flags = new Map<string, Severity>();
  // Alerts come strongest first: the first one citing a path is its flag.
  for (const { path, severity } of alerts) {
    if (path !== null && !flags.has(path)) flags.set(path, severity);
  }
  const rankOf = ({ flag }: ListedFile) =>
    flag === null ? SEVERITIES.length : rank(flag);
  return summary.files
    .map((file) => ({ ...file, flag: flags.get(file.path) ?? null }))
    .sort((a, b) => rankOf(a) - rankOf(b));
}

const STATUS_LETTERS: Record<ChangeStatus, string> = {
  added: "A",
  modified: "M",
  deleted: "D",
  renamed: "R",
};

// The volume analysis details, narrowed from `unknown`: only the two fields the banner shows.
function volumeOf(summary: Summary): { volume: number; band: string } | null {
  const details = summary.analyses.find((a) => a.id === "volume")?.details;
  if (typeof details !== "object" || details === null) return null;
  const { volume, band } = details as Record<string, unknown>;
  return typeof volume === "number" && typeof band === "string"
    ? { volume, band }
    : null;
}

const fileInUrl = () => new URLSearchParams(window.location.search).get("file");

// The screens of SPEC-V1.md: the banner, the alerts, then the files beside the tabs. Below 768 px,
// the CSS swaps the list for the picker.
export function Review({ summary }: { summary: Summary }) {
  const alerts = alertsOf(summary);
  const volume = volumeOf(summary);
  const files = filesOf(summary, alerts);
  // The file asked for by the URL (?file=<path>), so that a link opens it and the browser's Back button
  // returns to the previous one. Shared by the list, the picker and the Diff tab; a path outside the
  // review falls back to the first file listed, the most urgent one.
  const [requested, setRequested] = useState(fileInUrl);
  useEffect(() => {
    const onPopState = () => {
      setRequested(fileInUrl());
    };
    window.addEventListener("popstate", onPopState);
    return () => {
      window.removeEventListener("popstate", onPopState);
    };
  }, []);
  const found = files.findIndex(({ path }) => path === requested);
  const index = Math.max(found, 0);
  const selected = files[index]?.path ?? null;
  const setSelected = (path: string) => {
    if (path === selected) return;
    const url = new URL(window.location.href);
    url.searchParams.set("file", path);
    window.history.pushState(null, "", url);
    setRequested(path);
  };
  const goTo = (file: ListedFile | undefined) =>
    file &&
    (() => {
      setSelected(file.path);
    });

  return (
    <>
      <header className="banner">
        <h1>
          <span className="ref">{summary.range.branch}</span> vs{" "}
          <span className="ref">{summary.range.base}</span>
        </h1>
        <p className={`verdict verdict--${summary.verdict}`}>
          {summary.verdict === "pass" ? "Pass" : "Fail"}
        </p>
        {volume && (
          <p className={`volume volume--${volume.band}`}>
            {volume.volume} changed {volume.volume === 1 ? "line" : "lines"}
          </p>
        )}
      </header>

      <main>
        {alerts.length > 0 && (
          <ul className="alerts" aria-label="Alerts">
            {alerts.map((alert, index) => (
              <li key={index} className={`alert alert--${alert.severity}`}>
                <strong>{SEVERITY_LABELS[alert.severity]}</strong>
                {alert.path && <code>{alert.path}</code>}
                <span>{alert.message}</span>
              </li>
            ))}
          </ul>
        )}
        <div className="workspace">
          {files.length === 0 ? (
            <p className="content">No file changed.</p>
          ) : (
            <>
              <ul className="files" aria-label="Files">
                {files.map((file) => (
                  <li key={file.path}>
                    <button
                      type="button"
                      aria-current={file.path === selected}
                      onClick={() => {
                        setSelected(file.path);
                      }}
                    >
                      {/* The letter is for the eye; screen readers get the word. */}
                      <abbr title={file.status} aria-hidden="true">
                        {STATUS_LETTERS[file.status]}
                      </abbr>
                      <span className="sr-only">{file.status} </span>
                      <code>{file.path}</code>
                      <span>
                        {file.isBinary ? (
                          "binary"
                        ) : (
                          <>
                            <span className="added">+{file.additions}</span>{" "}
                            <span className="deleted">−{file.deletions}</span>
                          </>
                        )}
                      </span>
                      {file.flag && (
                        <small className={`alert--${file.flag}`}>
                          {SEVERITY_LABELS[file.flag]}
                        </small>
                      )}
                    </button>
                  </li>
                ))}
              </ul>
              <label className="picker">
                File
                <select
                  value={selected ?? ""}
                  onChange={(event) => {
                    setSelected(event.target.value);
                  }}
                >
                  {files.map(({ path, flag }) => (
                    <option key={path} value={path}>
                      {flag ? `${SEVERITY_LABELS[flag]}: ${path}` : path}
                    </option>
                  ))}
                </select>
              </label>
            </>
          )}
          <Tabs
            tabs={[
              {
                id: "diff",
                label: "Diff",
                content: selected && (
                  <Diff
                    key={selected}
                    path={selected}
                    onPreviousFile={goTo(files[index - 1])}
                    onNextFile={goTo(files[index + 1])}
                  />
                ),
              },
              { id: "commits", label: "Commits", content: null },
              {
                id: "contract",
                label: "Contract",
                content: <Contract summary={summary} />,
              },
            ]}
          />
        </div>
      </main>
    </>
  );
}
