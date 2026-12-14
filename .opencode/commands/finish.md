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
   `skip` or `TODO`.
3. On failure, fix **all** the problems reported, commit (contract format, why in the body,
   `Risk:` trailers) and go back to step 2. If three consecutive runs fail on the same step with
   the same error, stop and explain the blocker: do not write a report.
4. Review. Launch the `reviewer` subagent with only this message: `Base branch: main`.
   Never add context about the task. If the verdict is `ko`, or if you choose to fix `minor`
   findings, fix all the findings you address in a single commit and go back to step 2
   (a new review is required).
5. Report. Check that `HEAD` is the commit every step and the review ran on, then write
   `$(git rev-parse --git-common-dir)/diffview/<sha>.json` (`<sha>` = `git rev-parse HEAD`;
   create the directory if needed) in the format of contract section 6, with `"agent": "opencode"`
   and the review verdict summarised in the `code-review` step. Use `diffview report --template`
   and check with `diffview check` when the `diffview` command exists.
6. Pull request. Push with `git push -u origin HEAD` (never force). Open it with
   `gh pr create --base main`:
   - title: follows the commit convention (checked by the CI), summarising the whole branch;
   - body: summary of the change, decisions taken, the output of `scripts/review-map` (run on the
     final commit) under "Review map", steps that are not available yet, review verdict and remaining
     findings, and `Closes #<number>`.

   If a pull request already exists for the branch (`gh pr view`), push and update its body
   with `gh pr edit` instead.
7. Give the user the PR URL and the report path.
