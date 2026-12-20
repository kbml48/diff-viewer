<!-- The title follows the commit convention: `<type>(<scope>): <summary>` (checked by the CI).
The context, the approach and the files are in the validated design of the issue, the why in the commit
messages: write only what the reviewer checks against that design. Delete the comments once a section is filled. -->

Closes #

## Result

<!-- What changes for the user, in 1 to 3 sentences, with a CLI output or a screenshot. -->

## Design vs implementation

<!-- Written by the `spec-review` agent, with the numbers of the design of the issue: first the critical
components, unfolded, with the `path:lines` to read closely; then each scenario `S<n>` with the state of
its invariant; each element `P3-<n>` in deviation (Design / Done / Reason / Spec review); the changes
outside the design; the conforming elements, folded. Former format: the files of `## Fichiers` and the
items of `## Zones critiques`. -->

## Invariants

<!-- One row per `INV-n` of the design, written by `spec-review`. State: ✅ held, ⚠️ deviation, ❌ not
held, ✋ manual. -->

| Invariant | Test | State |
| --------- | ---- | ----- |
| INV-1     |      |       |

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
