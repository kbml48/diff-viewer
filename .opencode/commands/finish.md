---
description: Run the contract steps and the independent review, write the execution report, open the PR
---

Finish the current task by applying sections 4 to 6 of the diffview contract in `AGENTS.md`,
then open the pull request. Extra instructions (optional): $ARGUMENTS

1. Preconditions. The base branch is `main`. Stop and say so if the current branch is `main`,
   if the working tree is not clean, or if the issue number cannot be read from the branch name
   (`<type>/<number>-<slug>`).
2. Contract steps. Run `scripts/check all`: it runs every step of `.diffview.yml` in the contract
   order and stops at the first failure. If `main:.diffview.yml` defines a step with another
   command, run the `.diffview.yml` commands one by one instead, and leave out the steps marked
   `skip` (a step still `TODO` makes `check` fail: stop and explain it). Keep their output out of
   your context: redirect it, overwriting it at each run, to
   `> "$(git rev-parse --git-common-dir)/diffview/check-<number>.log" 2>&1` (one log per issue:
   worktrees share that directory; create it if needed). When it passes, read only the exit code;
   when it fails, read only the errors around the last `==> ` line, which names the step being run,
   or the end of the log when it has none (grep or tail the file). Delete that log, and only that
   one, at step 6 or when you stop.
3. On failure, fix **all** the problems reported, commit (contract format, why in the body,
   `Risk:` trailers) and go back to step 2. If three consecutive runs fail on the same step with
   the same error, stop and explain the blocker: do not write a report.
4. Mutation, once per task: after the first passing run of step 2, and only if no pull request
   exists for the branch yet (skip this step when `gh pr view` shows one: the session was relaunched
   after the PR was opened; if it fails for another reason than "no pull requests found", such as
   network or authentication, stop and explain it). It is not a contract step: it never goes in the
   report and is not run again after later commits. `<dir>` = `$(git rev-parse --git-common-dir)/diffview`
   (worktrees share it), `<result>` = `<dir>/mutation-<number>.md` and `<start>` = the oldest
   commit of the branch, `git rev-list --reverse --first-parent origin/main..HEAD | head -1` (it
   does not change when `origin/main` is merged in). Skip this step when the first line of `<result>`
   is `Branch start: <start>`: it holds the run already done for this branch, even after your
   context was compacted or the session restarted. Otherwise (no file, or one left by an earlier
   branch of the issue), write that line to `<result>`, overwriting it, run `git fetch origin main`,
   then `scripts/mutation` as is (default base `origin/main`): never choose the files or the tests
   it measures. Append its stdout to `<result>`, send its stderr (Stryker logs) to
   `<dir>/mutation-<number>.log`, read only the Markdown in `<result>` and append the duration.
   - Exit code 0: delete the log. For each `Survived` or `NoCoverage` mutant, either add a test and
     check that it fails with that mutation applied by hand (revert it afterwards), or accept the
     mutant with a reason (change not observable, equivalent expression…); append each decision to
     `<result>` as you take it. Put every added test in a single commit, then go back to step 2 (and
     on to step 5, not here). Without any added test, go on to step 5.
   - Non-zero exit code (Stryker could not run): the task is not blocked. Read only the end of the
     log for the cause, append it to `<result>`, delete the log and go on to step 5.

   Delete `<result>` once the PR is opened (step 7). Keep it when you stop on a blocker, including
   a failed push or `gh pr create`: the session that resumes the branch reuses it.
5. Review. Launch the `reviewer` subagent with only this message: `Base branch: main`.
   Never add context about the task. If the verdict is `ko`, or if you choose to fix `minor`
   findings, fix all the findings you address, from that review, in a single commit, then go back
   to step 2 (a new review is required). Never relaunch the review for one finding at a time.

   Design check, once the review verdict is `ok` with no fix left to commit (not a contract step: it
   never goes in the report). Run `git fetch origin main`, then launch the `design-check` subagent with
   only this message: `Base branch: origin/main. Issue: #<number>` (a stale local `main` would show
   the changes merged from `origin/main` as deviations). Write its answer, preceded by the line
   `Commit: <sha of HEAD>`, to `<dir>/design-check-<number>.md` (overwriting it) for step 7; if that
   file is missing or holds another commit at step 7, run the design check again; delete it once the
   PR is opened or updated. If its verdict is
   `écart structurant` (a structural deviation or an invariant whose test is missing), stop the task as
   blocked (`AGENTS.md`): comment on the issue with its deviations and invariant rows, and do not write
   a report. A `partial` invariant is either reported as is in the PR, or its test is strengthened in
   a commit. Any later commit requires a new review and a new design check.
6. Report. Check that `HEAD` is the commit every step, the review and the design check ran on. The report is
   `<report>` = `$(git rev-parse --git-common-dir)/diffview/<sha>.json` (`<sha>` =
   `git rev-parse HEAD`; create the directory if needed). Write the skeleton to a temporary file
   first, `scripts/diffview report --template > <report>.tmp`, and move it to `<report>` only if
   the command exits with 0, so that a failed build never leaves an empty report; delete
   `<report>.tmp` whatever the outcome. Replace every `TODO` in it: `"agent": "opencode"`, `ok`
   for each step that passed in the final run, and the review verdict summarised in the
   `code-review` step. Then run `scripts/diffview check` and keep its output for the PR:
   - exit code 0: the branch is ready;
   - exit code 1: read its `FAILURE` lines. Those tagged `[contract]` are about the report
     (missing, invalid, a `TODO` left, a step missing, another sha): fix the report, never the
     branch, and run `check` again, at most twice. Those tagged `[flagged-files-cited]` need a
     commit that touches the file and cites its path: make it and go back to step 2. Any other
     failure (volume over 400 lines, commit message, base `.diffview.yml`) cannot be fixed by a
     new commit: stop and explain it;
   - exit code 2: an environment error; stop and explain it.

   The PR is opened only once `check` exits with 0.
7. Pull request. Push with `git push -u origin HEAD` (never force). Open it with
   `gh pr create --base main --title '<title>' --body-file <file>` (`gh pr create` does not apply the
   template by itself), `<file>` written outside the working tree, e.g.
   `$(git rev-parse --git-common-dir)/diffview/pr-body-<sha>.md` (one file per commit: worktrees
   share that directory; delete it afterwards, whatever the outcome). Single quotes around the title
   keep its backticks from being run by the shell; write an apostrophe in it as `'\''`:
   - title: follows the commit convention (checked by the CI), summarising the whole branch;
   - body: `.github/pull_request_template.md`, every section filled in its order, its comments
     removed, `Closes #<number>` completed. It holds only what the reviewer checks against the
     design of the issue: the context, the approach and the files are in the issue, the why in the
     commit messages. In particular:
     - "Result": what changes for the user, in 1 to 3 sentences, with a CLI output or a screenshot;
     - "Design deviations": the deviations of the design check (step 5), one line each with its
       reason, or `None`. A structural deviation never reaches the PR: it stopped the task;
     - "Invariants": one row per `INV-n` from the design check, with its test and, in the Result column, its
       status (`proven` or `partial` with what is missing) and, for an automated test, its result in
       the final run of step 2;
     - "Read this": the `path:lines` excerpts of the design check with why each needs a close read,
       or `Nothing`;
     - "Follow-ups": the issues opened during the task, and the review findings left as is only if
       they are `major` or above, with the reason; or `None`. Never the history of the review passes;
     - "Verification", folded: the output of `scripts/diffview check` in a code block, the mutation
       result of step 4, from its `<result>` file (score, duration, mutants killed by the added
       tests, mutants accepted with their reason; or the script's message when it had nothing to
       mutate or no mutant could be tested, or the cause of the Stryker failure), and the report
       path, `<sha>` replaced by the full sha (keep the `$(git rev-parse --git-common-dir)` form:
       no local path in the PR).

   If a pull request already exists for the branch (`gh pr view`), push and update its body
   with `gh pr edit --body-file <file>` instead, keeping the same template and its mutation result.
8. Give the user the PR URL and the report path.
