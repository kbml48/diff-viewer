import type { Summary } from "./api/types.ts";

// The details of the contract analysis (ContractDetails in Diffview.Analyses.Contract), narrowed from `unknown`.
interface ContractStep {
  name: string;
  status: "ok" | "missing" | "skip";
  skipReason: string | null;
  command: string | null;
  durationMs: number | null;
  log: string | null;
  summary: string | null;
}

interface ContractDetails {
  reportPresent: boolean;
  agent: string | null;
  steps: ContractStep[];
}

const STATUS_LABELS: Record<ContractStep["status"], string> = {
  ok: "OK",
  missing: "Missing",
  skip: "Skipped",
};

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null;

const isTextOrNull = (value: unknown): value is string | null =>
  value === null || typeof value === "string";

function isStep(value: unknown): value is ContractStep {
  if (!isRecord(value)) return false;
  const { name, status, skipReason, command, durationMs, log, summary } = value;
  return (
    typeof name === "string" &&
    typeof status === "string" &&
    Object.hasOwn(STATUS_LABELS, status) &&
    [skipReason, command, log, summary].every(isTextOrNull) &&
    (durationMs === null || typeof durationMs === "number")
  );
}

function contractOf(summary: Summary): ContractDetails | null {
  const details = summary.analyses.find((a) => a.id === "contract")?.details;
  if (!isRecord(details)) return null;
  const { reportPresent, agent, steps } = details;
  return typeof reportPresent === "boolean" &&
    isTextOrNull(agent) &&
    Array.isArray(steps) &&
    steps.every(isStep)
    ? { reportPresent, agent, steps }
    : null;
}

// A report file without agent is invalid or about another commit: the alerts say which.
function reportStateOf(contract: ContractDetails): string {
  if (!contract.reportPresent) return "No execution report";
  return contract.agent === null
    ? "Unusable execution report (see the alerts)"
    : "Execution report";
}

// The contract view (the Contract tab of #170): the execution report of the tip and every contract step, in the
// contract order. The report fields are written by the agent: they are shown as plain text, as is.
export function Contract({ summary }: { summary: Summary }) {
  const contract = contractOf(summary);
  if (!contract) return null;
  const sha = summary.range.branchSha;

  return (
    <section className="contract" aria-labelledby="contract-title">
      <h2 id="contract-title">Contract</h2>
      <p>
        {reportStateOf(contract)} for <code>{sha}</code>
        {contract.agent !== null && (
          <>
            , written by <strong>{contract.agent}</strong>
          </>
        )}
      </p>
      <ol className="steps" aria-label="Contract steps">
        {contract.steps.map((step) => (
          <li key={step.name} className={`step step--${step.status}`}>
            <strong>{step.name}</strong>{" "}
            <span>{STATUS_LABELS[step.status]}</span>
            {step.skipReason !== null && <span>: {step.skipReason}</span>}
            <StepFields step={step} />
          </li>
        ))}
      </ol>
    </section>
  );
}

function StepFields({ step }: { step: ContractStep }) {
  const fields: [string, string | null][] = [
    ["Command", step.command],
    [
      "Duration",
      step.durationMs === null ? null : `${String(step.durationMs)} ms`,
    ],
    ["Summary", step.summary],
  ];
  const shown = fields.filter(
    (field): field is [string, string] => field[1] !== null,
  );
  if (shown.length === 0 && step.log === null) return null;

  return (
    <dl>
      {shown.map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{label === "Command" ? <code>{value}</code> : value}</dd>
        </div>
      ))}
      {step.log !== null && (
        <div>
          <dt>Log</dt>
          <dd>
            <pre>{step.log}</pre>
          </dd>
        </div>
      )}
    </dl>
  );
}
