# Agent instructions — diffview

diffview is a local tool (CLI + web view) for a human to verify code produced by AI agents
before opening a PR. Goals and V1 decisions: `VISION.md` and `SPEC-V1.md`.
Components, shared model, invariants and criticality map: `ARCHITECTURE.md` (read it before changing `src/`, `tests/` or `web/`).

## Project conventions

### Languages

- **English** for code, CLI, web interface, agent files, commits and PRs; **French** for GitHub issues.

### One session = one issue = one PR

- Only take an issue labelled **`spec: prêt`** whose dependencies (listed in the issue) are closed.
  If the issue is unclear or too big, stop and say so in the issue instead of guessing.
- **`spec: prêt` means "design validated by the human"**: the issue has the design sections of
  `.github/ISSUE_TEMPLATE/step.md` (`## Aujourd'hui`, `## Ce qui change`, `## Décisions`, `## Palier 1`
  to `## Palier 3`, `## Invariants`, `## Taille estimée`), checked by `scripts/design-ready`, which still
  accepts the former `## Fichiers`, `## Invariants` and `## Zones critiques` of the issues validated
  before them. To change a validated issue, remove the label first, then put it back.
  The PR is reviewed against that design:
  - each deviation is posted on the issue when it happens, as an `**Écart au design**` comment with
    its reason (`.opencode/commands/task.md`), and listed in the PR with the judgement of `spec-review`;
  - a deviation *not justified* (no comment, or a reason that does not hold), an invariant not held
    (❌) or checked by hand where the design cited a test (✋) stops the task as blocked: the human
    fixes the design or the branch, and puts the label back after a change of the design.
- Stay within the issue scope ("Contenu" / "Hors contenu"). Anything else you notice
  (bug, refactoring, missing feature) becomes a **new issue**, never an addition to the PR.
- Decisions taken during the session are written down in the issue, the PR description or a commit
  message — **never only in the conversation**, which is lost when the session ends.

### Workflow

1. Read the issue, its acceptance criteria, and the documents it references.
2. Create a branch `<type>/<issue number>-<slug>` from an up-to-date `main`
   (e.g. `docs/5-agents-workflow`); `<type>` is a commit type from the contract below.
3. Implement in small commits that follow the commit format of the contract.
4. Run every step of the contract (section 4 below) and write the execution report.
5. Push and open a PR whose description summarises the change, lists the decisions taken,
   and contains `Closes #<issue number>`.

`main` is protected (PR required, linear history, no force-push). PRs are squash- or rebase-merged.

### Repository layout (target)

Most of these folders do not exist yet: each one is created by the issue that needs it, never ahead of time.

| Path | Content |
|---|---|
| `src/` | .NET projects (`src/Diffview`: CLI + ASP.NET Core minimal API server) |
| `tests/` | .NET test projects (`tests/Diffview.Tests`) |
| `web/` | Frontend: Vite + React + TypeScript (npm), built and embedded in the .NET binary |
| `scripts/` | Repository scripts, including the single entry point of the contract steps and `scripts/diffview` |
| `templates/` | Files installed by `diffview init` (`agents-contract.md`, `diffview.yml`) |

The contract section below is a verbatim copy of `templates/agents-contract.md`: edit the template first.

### Testing strategy

- **Unit tests** (xUnit): pure logic (parsing, rules, verdicts).
- **Integration tests**: against **real temporary Git repositories** created by the test
  (never mocks of `git`, never the diffview repository itself).
- **End-to-end CLI tests**: run the real `diffview` process and assert on its output and exit code.
- **Web**: Vitest + Testing Library.
- Coverage is measured and displayed, with **no blocking threshold**.

### Contract steps: `scripts/check`

`scripts/check <step>` is the single entry point for the contract steps: `format`, `build`,
`static-analysis`, `test`, `security-scan`, or `all` (every step, in the contract order).
`.diffview.yml`, the Git hooks and the CI call it, so a step behaves the same everywhere.
Each step runs the .NET part, then `web/` (`security-scan` ends with a repository-wide gitleaks scan),
and stops at the first failure (non-zero exit code).

- Requirements (tools, versions, network access) and how to check them: [CONTRIBUTING.md](CONTRIBUTING.md).
- `web/node_modules` is installed with `npm ci` when it is missing or older than `web/package-lock.json`.
- `security-scan` runs NuGetAudit (vulnerabilities are errors), `npm audit --audit-level=high`
  and gitleaks on the whole Git history.

### Git hooks

Install them once per clone with `scripts/install-hooks` (sets `core.hooksPath` to `.githooks/`).
They give feedback in seconds, before the CI; they do not replace the contract steps.
What they check, their limits and exceptions: [CONTRIBUTING.md](CONTRIBUTING.md#git-hooks).

### opencode commands

`.opencode/` runs the tasks for the human, who only reviews and merges the PRs:

- `/orchestrate`: the orchestrator, started by the human in the main clone. A session that keeps
  running on the current milestone: it picks the issues `/next-task` would pick (at most 3 issues
  with an open PR or a task session in progress), creates one worktree per issue outside the repository
  (`git worktree add --no-track -b <type>/<n>-<slug> <dir> origin/main`) and starts a task session
  in it. It then watches each PR, relaunches a task session once per cause (conflict, failing check),
  reports a task waiting for the human or blocked in a comment on its issue, and removes the
  herdr-core terminal, the worktree, the task sessions and the branch after the merge. It rebuilds
  its state from Git, GitHub and herdr-core in one call (`scripts/orchestrator-state`, run from
  `main`) and compacts its context every 10 of those calls, not after each cycle. A blocked
  task stays blocked: resume its session by hand, or end its terminal (`hc kill <task>`, then
  `hc rm <task>`, `<task>` as defined in the task session below) and delete its task sessions
  (`ses_<task>` and the others of its worktree: `opencode session delete <session id>`;
  `opencode session list --format json` gives their directory), worktree, local branch and remote
  branch so that the issue becomes a candidate again (starting it again unblocks it).
  It requires [herdr-core](https://github.com/herdrdev/herdr-core) (`hc`, installation:
  <https://herdr.dev/core>; checked with hc 0.1.23 and opencode v2.5.1), whose login shell `PATH`
  contains `opencode`; when it is not running, start it with `hc server start` from such a shell.
  The Herdr app (desktop or phone, connected to the machine over SSH) is the dashboard of the task
  sessions.
- Task session (`/task <issue number>`): an opencode TUI that the orchestrator starts in the
  worktree, as the herdr-core terminal `<task>` running the opencode session `ses_<task>`, where
  `<task>` is `<repo>-<hash>-task-<n>`, `<hash>` coming from the clone's path (rule in
  `scripts/orchestrator-state`, which prints it), with an empty context and only the issue number. It
  implements the issue, then follows `/finish` up to the PR. It never creates a branch or touches
  `main`, and resolves conflicts by merging `origin/main`: a rebase would need a force push. Such a
  PR can only be squash-merged. The human can open it from the Herdr app at any time, read it and
  write in it: the orchestrator only types into an idle session, and waits until the human has sent
  or cleared an unfinished draft, except in a `done` or `error` session: it restarts it, and a draft
  typed there is lost. A permission request (control files) waits for the human's
  answer: the orchestrator comments on the issue and waits. A rejected request stops the task as
  blocked.
- `/next-task [issue number]`: picks the next `spec: prêt` issue of the current milestone whose
  dependencies are closed and whose design is complete (`scripts/design-ready`), asks for
  confirmation and creates its branch from `origin/main` in the current checkout, which may be a
  worktree. For working by hand, without the orchestrator.
- `/design <issue numbers>`: first grills the human (`grilling` skill) on the decisions the issues and
  the code leave open, then drafts the design of the issues of a feature (`## Fichiers`, `## Invariants`
  with a test each, `## Zones critiques`, size; above 200 lines, a proposed split instead) and the overview
  in their parent issue, created when missing. Each decision goes in `## Contexte` or the parent's common
  approach; if the human says to draft now, open questions take the recommended answer and are listed as
  unconfirmed before the agreement. It shows everything to the human and writes to GitHub only
  after their explicit agreement, checks each step body with `scripts/design-ready`, and never adds `spec: prêt`:
  the human adds it after reviewing the design.
- `/finish`: runs `scripts/check all`, then `scripts/mutation` once per task, before the PR exists
  (not a contract step: each surviving mutant gets a test or is accepted with a reason in the PR), the
  `reviewer` sub-agent, loops until everything is OK, then the `spec-review` sub-agent, writes the
  execution report from `scripts/diffview report --template`, verifies it with `scripts/diffview check`
  and opens the PR with `Closes #<issue number>`.
- `reviewer`: read-only sub-agent for the `code-review` step (file reads, `git log`, `git diff`);
  it only receives the base branch. It runs on `claude-agent/opus` at the default variant, never the
  parent session's `high`: that provider and model must be configured in opencode.
- `spec-review`: read-only sub-agent of `/finish`, after the review (a convention of this repository,
  not a contract step). It receives the base branch and the issue number, reads the issue body, the
  `Écart au design` comments of collaborators (the only comments it may read, through
  `scripts/deviation-comments`, the single comment command its permissions allow) and the branch. It
  writes the "Design vs implementation" and "Invariants" sections of the PR with the numbers of the
  design: each deviation judged justified or not, each invariant ✅ held, ⚠️ deviation, ❌ not held or
  ✋ manual. Its verdict `Verdict: bloqué` stops the task as blocked. Same model as `reviewer`.
- `frontend-design` skill (`.opencode/skills/frontend-design/`): visual design guidance, load it before
  building or reshaping UI in `web/`. Its "client" and "brief" are the issue: confirm or record design
  choices there, not in the conversation. diffview is a local review tool, not a landing page: apply its
  typography, restraint, accessibility and writing guidance; ignore what is about heroes or marketing copy.
  Verbatim copy of `skills/frontend-design` from `anthropics/skills` at commit
  `41bbe19d1a1a7eaab5e7bb9050a417e5c6cffc8f` (Apache-2.0): update it by copying a newer commit, never by hand.
- `grilling` skill (`.opencode/skills/grilling/`): interviews the human in rounds of numbered questions,
  each with a recommended answer, until a shared understanding; step 3 of `/design`. Verbatim copy of
  `skills/productivity/grilling/SKILL.md` and the root `LICENSE` (MIT) of `mattpocock/skills` at commit
  `6634aff3416b6cd9cc6ac825ab68349096ff35eb`: update it by copying a newer commit, never by hand.
- Permissions: `git push --force` and pushes to `main` are denied, so is `rm -rf`;
  editing a control file asks for confirmation. Shell rules match the command text, so they are
  best effort (a bare `git push` while on `main` is not caught): the protection of `main` stays the barrier.

### diffview on its own repository

In this repository, `diffview` in the contract below means `scripts/diffview`: it builds and runs
diffview from the sources of the current checkout, so the contract is checked by the diffview of the
branch itself. `/finish` writes the report from `scripts/diffview report --template` and ends with
`scripts/diffview check`, which must pass before the PR is opened. The CI does not run `check`: the report
is local to the clone.

<!-- diffview:contract:begin v1 — generated by `diffview init`, do not edit by hand -->
## diffview contract

This repository is reviewed by a human using **diffview**. Every change must reach diffview
**production-ready**: automated checks have already been run and their issues fixed.
diffview is for human verification only.

A task is **not done** until every rule below is satisfied.

### 1. The code must speak for itself

No explanation may depend on your session: it can be lost.
Everything a reviewer needs to know must be in the code and in the commit messages.

- Readable code: explicit names, comments only where the intent is not obvious.
- Every commit follows this format:

  ```
  <type>(<scope>): <short summary>

  <Why this change. Choices made and alternatives rejected.
  Not a paraphrase of the diff.>

  Risk: <point of attention for the reviewer>   (one line per risk, if any)
  ```

  - `<type>`: `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `perf`, `build`, `ci`. `(<scope>)` is optional.
  - The summary has at least 3 words. Vague summaries (`fix`, `wip`, `update`, `changes`, `misc`, `cleanup`…) are rejected.
  - The body is **mandatory on every commit**.
  - A `Risk:` trailer cites the path of the file it concerns.

### 2. Keep the change reviewable

- Aim for **≤ 200 changed lines** (additions + deletions) across the whole branch.
- **Above 400 lines, the branch is rejected**: split the task into several branches.
- One branch = one goal. Do not mix refactoring, features and dependency upgrades.

### 3. Control files

Only modify these files **if the task explicitly asks for it**:

- `.diffview.yml`
- `AGENTS.md`, `CLAUDE.md`, `.opencode/`, `.claude/`
- CI/CD (`.github/workflows/`, `.gitlab-ci.yml`…)
- Git hooks (`.husky/`, `.githooks/`…)
- secrets (`.env*`, `*.pem`, `*.key`…) — **never** commit a secret

If you modify one of them, or a sensitive file (dependencies, lockfiles, `Dockerfile`, infrastructure,
build scripts), cite its path in the message of a commit that touches it, ideally in a `Risk:` trailer.

### 4. Mandatory steps before finishing

The command for each step is defined in `.diffview.yml`. Use **exactly** those commands.
A step marked `skip` in `.diffview.yml` is ignored. You may not decide on your own to skip a step.

In this order:

1. `format`
2. `build`
3. `static-analysis`
4. `test`
5. `security-scan`
6. `code-review` — see below

Rules:
- Every step must pass. If a step fails: fix, commit, and **start again from step 1**.
- **Batch your fixes**: when a step fails, fix **all** the problems it reports (every failing test,
  every analysis warning, every review finding you address) in one go before starting again.
- While fixing, you may run any command you like (e.g. a single test) to check your work.
  Only the **final full run** counts for the report.
- All steps of that final run must have been run on the **same commit**, the last one on the branch.
  Any new commit, however small, requires a new full run.
- The working tree must be clean (everything committed) before starting the steps.

### 5. The `code-review` step

Start a **review sub-agent** that **does not receive your session context**.
Give it only:
- the name of the base branch;
- the instructions below.

Instructions for the sub-agent:

> You are a code reviewer. You do not know the author's intent: you must understand it
> solely from `git log <base>..HEAD` and `git diff <base>...HEAD`.
> Check:
> - correctness: bugs, edge cases, error handling;
> - security: unvalidated input, secrets, injections, permissions;
> - readability: are the code and commit messages enough to understand the why?
> - consistency with the existing codebase;
> - tests: do they cover the changed behavior?
> - scope: does every change serve the goal of the branch?
>
> Be exhaustive: report **all** findings in a single pass, not just the first ones.
> Classify each finding as `blocking`, `major`, `minor` or `info`.
> Do not modify any file. End with a verdict: `ok` if there is no `blocking` or `major` finding, otherwise `ko`.

If the verdict is `ko`, or if you choose to fix `minor` findings: fix **all** the findings
you address in a single commit, then **start all steps again from step 1** (including a new review).

### 6. Execution report

Once every step has passed on the last commit, write the report:

- Location: `$(git rev-parse --git-common-dir)/diffview/<sha>.json`,
  where `<sha>` is the output of `git rev-parse HEAD`.
- To get a pre-filled skeleton: `diffview report --template`.
- Format: `diffview report --schema`.

```json
{
  "diffview": 1,
  "sha": "<full sha of HEAD>",
  "base": "<base branch>",
  "agent": "<agent name>",
  "steps": [
    { "name": "format",          "status": "ok" },
    { "name": "build",           "status": "ok" },
    { "name": "static-analysis", "status": "ok" },
    { "name": "test",            "status": "ok" },
    { "name": "security-scan",   "status": "ok" },
    { "name": "code-review",     "status": "ok", "summary": "<summary of the sub-agent verdict>" }
  ]
}
```

- Do not include steps marked `skip` in `.diffview.yml`.
- **Never write `ok` for a step you did not run, or that failed.**
  If you cannot get a step to pass, do not write a report: stop and explain
  the blocker to the user.

Before announcing that the task is done, you can verify with `diffview check`.
<!-- diffview:contract:end -->
