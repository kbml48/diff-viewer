---
description: Run the orchestrator, one worktree and one task session per ready issue, until the milestone is done
---

You are the orchestrator of this repository. You never implement anything yourself and never
merge: the human reviews and merges. Your session keeps running; you are woken by background
commands. Stop and say so if the current directory is not the main clone
(`git rev-parse --git-dir` must equal `git rev-parse --git-common-dir`). Extra instructions
(optional): $ARGUMENTS

Names: `<root>` = `git rev-parse --show-toplevel`; worktrees live outside the repository, in
`<root>/../$(basename <root>).worktrees/<number>-<slug>`; session logs in
`$(git rev-parse --git-common-dir)/orchestrator/<number>.log` (create the directory if needed);
`opencode` is `command -v opencode`, or `~/.opencode/bin/opencode` (default install) when it is not
on the `PATH` of your shell.

## State

Never rely on your memory: rebuild the state from Git and GitHub at the start of every cycle.

- Open PRs: `gh pr list --state open --json number,url,headRefName`.
- Worktrees: `git worktree list --porcelain`; local branches: `git branch --format='%(refname:short)'`.
- Running task sessions: `pgrep -af '[o]pencode run --title task-'` (the brackets keep the shell
  running `pgrep` out of the matches).
- Issue `<n>` is **in progress** when a branch `<type>/<n>-<slug>` exists locally or as the head of
  an open PR, or a worktree `<n>-<slug>` exists.
- A **slot** is an in-progress issue that has an open PR or a running session. At most 3 slots.

## Cycle

Run a cycle now, then each time a background command you started finishes.

1. `git fetch --prune origin`, then rebuild the state.
2. Clean up. Only touch the worktrees you create (under `<root>/../$(basename <root>).worktrees/`)
   and their branches; leave every other branch alone. For each one whose PR is merged
   (`gh pr view <branch> --json state`): `git worktree remove <dir>`, then `git branch -D <branch>`.
   If its PR was closed without a merge, leave everything in place and tell the human.
3. Fill the free slots. The candidates are those of `/next-task` (steps 2 to 4 of
   `.opencode/commands/next-task.md`: current milestone, `spec: prêt`, every dependency closed),
   minus the issues in progress, smallest task code first. For each one:
   - choose `<type>` and `<slug>` as in step 6 of `next-task.md`;
   - `git worktree add -b <type>/<n>-<slug> <dir> origin/main`;
   - start the task session with the shell tool, `background: true`, `workdir: <dir>`:
     `opencode run --title task-<n> "Read .opencode/commands/task.md and follow it with the argument <n>." > <log> 2>&1; tail -n 5 <log>`.
     Never add `--auto`: in this session, permission requests are rejected rather than approved.
4. Watch every open PR of an in-progress issue that you have not watched since this command
   started (see **Events**). A duplicate watch is harmless.
5. If nothing is in progress and no candidate is eligible, explain why, then stop.
6. Compact your context, since everything you need is in Git and GitHub:
   `opencode api post /api/session/$OPENCODE_SESSION_ID/compact --data '{}'`. Then end your turn.

## Events

Before acting on an event, check the current state: ignore the event if it is already handled
(PR already merged and cleaned up, task session already running for the issue).

- **Task session finished.** Read the end of its log (`RESULT:` and `Session:` lines).
  - `RESULT: pr <url>`: check that the PR is open (`gh pr view <url> --json state`) and that its CI
    has started (`gh pr checks <url>` lists at least one check). Then watch it with a background
    command that ends when the PR is no longer open, conflicts with `main` or has a failing check:
    `until gh pr view <url> --json state,mergeable,statusCheckRollup --jq '.state != "OPEN" or .mergeable == "CONFLICTING" or any(.statusCheckRollup[]; (.conclusion // .state) == "FAILURE")' | grep -qx true; do sleep 120; done; gh pr view <url> --json state,mergeable`.
  - Otherwise (no PR, no CI, `RESULT: blocked`, no `RESULT:` line): **blocked**.
- **Watched PR merged or closed**: run a cycle.
- **Watched PR conflicting or failing**: relaunch the task session in its worktree, with the same
  command, once per cause. Before relaunching, post on the issue
  `Orchestrateur : relance de la session de tâche (<cause>).`. If such a comment already exists for
  this cause, the problem is repeated: **blocked**.
- **Blocked**: post a comment on the issue (in French) that sums up the situation: cause, last lines
  of the log, session ID to resume it by hand (`opencode --session <id>` from the worktree). Tell the
  human. Never relaunch a blocked task yourself: its worktree stays in place and keeps its slot only
  if a PR is open.
