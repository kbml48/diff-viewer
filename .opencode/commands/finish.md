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
   one, at step 5 or when you stop.
3. On failure, fix **all** the problems reported, commit (contract format, why in the body,
   `Risk:` trailers) and go back to step 2. If three consecutive runs fail on the same step with
   the same error, stop and explain the blocker: do not write a report.
4. Review. Launch the `reviewer` subagent with only this message: `Base branch: main`.
   Never add context about the task. If the verdict is `ko`, or if you choose to fix `minor`
   findings, fix all the findings you address, from that review, in a single commit, then go back
   to step 2 (a new review is required). Never relaunch the review for one finding at a time.
5. Report. Check that `HEAD` is the commit every step and the review ran on. The report is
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
6. Pull request. Push with `git push -u origin HEAD` (never force). Open it with
   `gh pr create --base main --title '<title>' --body-file <file>` (`gh pr create` does not apply the
   template by itself), `<file>` written outside the working tree, e.g.
   `$(git rev-parse --git-common-dir)/diffview/pr-body-<sha>.md` (one file per commit: worktrees
   share that directory; delete it afterwards, whatever the outcome). Single quotes around the title
   keep its backticks from being run by the shell; write an apostrophe in it as `'\''`:
   - title: follows the commit convention (checked by the CI), summarising the whole branch;
   - body: `.github/pull_request_template.md`, every section filled in its order, its comments
     removed, `Closes #<number>` completed. In particular:
     - "Approach" names the file and the type/function (or the section, for docs) of each step;
     - "Files changed" comes from the `--files` table of `scripts/review-map --files` run on the
       final commit: same files, same order, same "Category"; add the "What changed" column
       (lockfiles and trivial edits may share a row, placed where their files are, with their category);
     - "Review map and volume" contains the rest of that output (the table by category, the volume
       and the unclassified files);
     - "Verification" gives the result of each step, the review verdict and the findings left
       as is, the output of `scripts/diffview check` in a code block, and ends with the report path,
       `<sha>` replaced by the full sha
       (keep the `$(git rev-parse --git-common-dir)` form: no local path in the PR).

   If a pull request already exists for the branch (`gh pr view`), push and update its body
   with `gh pr edit --body-file <file>` instead, keeping the same template.
7. Give the user the PR URL and the report path.
