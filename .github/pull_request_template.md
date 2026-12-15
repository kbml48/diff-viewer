<!-- The title follows the commit convention: `<type>(<scope>): <summary>` (checked by the CI).
Write for a reviewer who has not read the issue nor the session: after this description, they must know
what problem was solved, how, and which files to open. Delete the comments once a section is filled. -->

Closes #

## Context

<!-- The problem, in a few sentences, readable without opening the issue:
- what was missing or wrong before this PR, and why it matters;
- what is true once it is merged (the observable result: a command, an output, a behavior);
- the spec sections it implements (`SPEC-V1.md`, "…"), if any. -->

## Decisions

<!-- One bullet per decision taken during the task, including how an ambiguous point of the issue
was interpreted:
- **<choice>**: why. Rejected: <alternative>, because <reason>.
Only real choices: not what the issue already imposes. -->

## Approach

<!-- How the problem is solved, so that the diff reads as the expected implementation of a known plan.
Describe the flow from input to output as numbered steps, each naming the file and the
type/function that does it (or the section, for a docs or config change), e.g.:

1. `CheckCommand.Run` (`src/Diffview/CheckCommand.cs`) runs every analysis on the review.
2. For each changed file, `FileFlags.Classify` (`src/Diffview/Analyses/FlaggedFiles/FileFlags.cs`)
   returns a control file, a critical point or null: control wins, a rename is judged on both paths.
3. …

Then list the edge cases handled and where (empty diff, rename, binary, error…).
A small diagram (Mermaid or ASCII) is welcome when the flow branches. -->

## Files changed

<!-- Every changed file, with the rows, their order and the "Category" column copied from the
`--files` table of `scripts/review-map --files` (review order: critical, unclassified, production, test,
fixture, docs-config, lockfiles; ARCHITECTURE.md "Criticality map"). Add "What changed": what changed
in the file, not a paraphrase of the diff. Lockfiles and trivial edits may share one row, placed where
their files are and with their category. -->

| File | Category | What changed |
| ---- | -------- | ------------ |
|      |          |              |

## Review map and volume

<!-- Output of `scripts/review-map` run on the final commit, without its `--files` table; its "Volume"
line gives the changed lines (lockfiles excluded: ≤ 200 aimed, > 400 rejected). Above 200, say why the branch was not split. -->

## Risks and points of attention

<!-- - Control files (contract section 3) and sensitive files (dependencies, lockfiles, build scripts…)
  touched, with their path, or "None".
- Where the reviewer should look hardest, and why (a tricky condition, a behavior change, a security
  boundary), or "None". -->

## Out of scope and follow-ups

<!-- What the PR deliberately does not do, known limitations, and the issues opened for what was
noticed on the way (#n), or "None". -->

## Verification

<!-- Result of the final run, all on the last commit of the branch. -->

| Step            | Result |
| --------------- | ------ |
| format          |        |
| build           |        |
| static-analysis |        |
| test            |        |
| security-scan   |        |
| code-review     |        |

<!-- The review verdict, and the findings left as is (with the reason). -->

<!-- Mutation (`scripts/mutation`, run once by `/finish` before the review): the score, the duration,
the number of mutants killed by the tests added for it (each checked by applying the mutation by
hand), and each mutant accepted with its reason. Or the script's message when it had nothing to
mutate or no mutant could be tested, or the reason Stryker could not run. -->

<!-- Output of `scripts/diffview check` on the last commit. -->

```text
```

<!-- Replace `<sha>` below with the full sha of the last commit; keep the `$(git rev-parse …)` form,
which does not expose a local path. -->

Report: `$(git rev-parse --git-common-dir)/diffview/<sha>.json`
