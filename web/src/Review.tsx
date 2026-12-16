import {
  SEVERITIES,
  type Finding,
  type Severity,
  type Summary,
} from "./api/types.ts";
import { Contract } from "./Contract.tsx";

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

// The volume analysis details, narrowed from `unknown`: only the two fields the banner shows.
function volumeOf(summary: Summary): { volume: number; band: string } | null {
  const details = summary.analyses.find((a) => a.id === "volume")?.details;
  if (typeof details !== "object" || details === null) return null;
  const { volume, band } = details as Record<string, unknown>;
  return typeof volume === "number" && typeof band === "string"
    ? { volume, band }
    : null;
}

// The banner and the alerts of the screens of SPEC-V1.md; the file list and the tabs come below them. Until
// the tabs exist (#170), the contract view is shown below the alerts.
export function Review({ summary }: { summary: Summary }) {
  const alerts = alertsOf(summary);
  const volume = volumeOf(summary);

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
        <Contract summary={summary} />
      </main>
    </>
  );
}
