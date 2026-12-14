<!-- The title follows the commit convention: `<type>(<scope>): <summary>` (checked by the CI). -->

Closes #

## Why

<!-- The goal of the change and the decisions taken (choices made, alternatives rejected). -->

## Volume

<!-- Changed lines (additions + deletions, lockfiles excluded): ≤ 200 aimed, > 400 rejected. -->

## Review map

<!-- Output of `scripts/review-map`: changed files and lines by criticality category
(ARCHITECTURE.md, "Criticality map"). Review the critical and unclassified files first. -->

## Control files and critical points

<!-- Paths of the control files (contract section 3) and sensitive files (dependencies, lockfiles,
build scripts…) touched, or "None". -->

## Risks

<!-- Points of attention for the reviewer, or "None". -->

## Contract steps

<!-- Result of the final run, all on the last commit of the branch. -->

| Step            | Result |
| --------------- | ------ |
| format          |        |
| build           |        |
| static-analysis |        |
| test            |        |
| security-scan   |        |
| code-review     |        |

<!-- Review verdict, findings left as is, and steps not available yet. -->

Report: `$(git rev-parse --git-common-dir)/diffview/<sha>.json`
