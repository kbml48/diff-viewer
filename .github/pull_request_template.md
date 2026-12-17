<!-- The title follows the commit convention: `<type>(<scope>): <summary>` (checked by the CI).
The context, the approach and the files are in the validated design of the issue, the why in the commit
messages: write only what the reviewer checks against that design. Delete the comments once a section is filled. -->

Closes #

## Result

<!-- What changes for the user, in 1 to 3 sentences, with a CLI output or a screenshot. -->

## Design deviations

<!-- `None`, or one line per deviation from the design of the issue, with its reason: a file changed
outside `## Fichiers`, a planned file left untouched, another approach. -->

## Invariants

<!-- One row per invariant of the issue (`## Invariants`): the test that proves it, its result in the final run. -->

| Invariant | Test | Result |
| --------- | ---- | ------ |
| INV-1     |      |        |

## Read this

<!-- `Nothing`, or one line per excerpt of the critical zones of the design (`## Zones critiques`):
`path:lines` on the last commit, and why it needs a close read. -->

## Follow-ups

<!-- `None`, or the issues opened during the task (#n), and the review findings left as is
only if they are `major` or above, with the reason. -->

<details><summary>Verification</summary>

<!-- Output of `scripts/diffview check` on the last commit. -->

```text
```

<!-- Mutation (`scripts/mutation`): the score, the duration, the mutants killed by the added tests and
each mutant accepted with its reason; or why it had nothing to mutate or could not run. -->

Mutation:

<!-- Replace `<sha>` with the full sha of the last commit; keep the `$(git rev-parse …)` form,
which does not expose a local path. -->

Report: `$(git rev-parse --git-common-dir)/diffview/<sha>.json`

</details>
