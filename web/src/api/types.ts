// The JSON of the diffview server, mirroring the DTOs of Diffview.Output; each view adds the types of the
// endpoint it reads. Each union comes from an `as const` array in the order of its C# enum.

export const VERDICTS = ["pass", "fail"] as const;
export type Verdict = (typeof VERDICTS)[number];

// Display order of findings: control files, failures, critical points and volume 🟠, information.
export const SEVERITIES = [
  "strongWarning",
  "failure",
  "warning",
  "info",
] as const;
export type Severity = (typeof SEVERITIES)[number];

export const CHANGE_STATUSES = [
  "added",
  "modified",
  "deleted",
  "renamed",
] as const;
export type ChangeStatus = (typeof CHANGE_STATUSES)[number];

// /api/summary
export interface Summary {
  range: {
    branch: string;
    branchSha: string;
    base: string;
    baseSha: string;
    mergeBase: string;
  };
  verdict: Verdict;
  files: ChangedFile[]; // in Git's order
  analyses: Analysis[]; // in registry order
}

export interface ChangedFile {
  path: string;
  oldPath: string | null; // renames only
  status: ChangeStatus;
  additions: number;
  deletions: number;
  isBinary: boolean;
}

export interface Analysis {
  id: string;
  findings: Finding[];
  details: unknown; // specific to the analysis: the view that reads it narrows it
}

export interface Finding {
  severity: Severity;
  message: string;
  path: string | null;
}

// /api/commits: the commits of the branch, oldest first
export interface Commit {
  sha: string;
  title: string;
  body: string; // without the trailer block, empty when there is none
  trailers: Trailer[]; // in order, repeated keys kept
  files: CommitFile[]; // path after rename
}

export interface Trailer {
  key: string;
  value: string;
}

export interface CommitFile {
  path: string;
  additions: number;
  deletions: number;
}
