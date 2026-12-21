---
description: Pick the next ready issue of the current milestone and create its branch
---

Choose the next issue to work on and prepare its branch, following the session conventions of
`AGENTS.md`. Do not implement anything. Requested issue (optional): $ARGUMENTS

1. Stop and say so if the working tree is not clean. Otherwise update `origin/main`
   (`git fetch origin`). Do not switch to `main`: it may be checked out in another worktree.
2. The current milestone is the open milestone with the earliest due date; milestones without a
   due date come after, by lowest number:
   `gh api --paginate 'repos/{owner}/{repo}/milestones?state=open&per_page=100'`.
3. List its candidates: open issues labelled `spec: prêt`
   (`gh issue list --milestone "<title>" --label "spec: prêt" --state open --limit 200 --json number,title,body`).
   If an issue was requested, it is the only candidate, whatever its milestone, but it must still
   be open and labelled `spec: prêt`.
4. Read the `## Dépendances` section of each candidate. A dependency is written `#<number>` or as
   a task code such as `E5`, which designates the issue whose title starts with `[E5]`.
   A candidate is eligible only when every dependency is closed (`gh issue view <n> --json state`).
   When a dependency cannot be resolved, the candidate is not eligible.
   A candidate is eligible only when its design is complete: with the version of `main`,
   `bash -o pipefail -c 'gh issue view <n> --json body --jq .body | node -e "$(git show origin/main:scripts/design-ready)"'`
   exits with code 0 **and** prints `design: complete` (an unreadable script also exits with 0, silently).
   Exit code 1 without a `gh` error: it printed the missing parts of the design, one per line.
   Any other outcome is an error to report, and the candidate is not eligible.
5. Propose the eligible issue with the smallest task code (or issue number). List the other
   candidates with the reason they are not eligible: the dependencies that block them, the missing
   parts of their design. Ask the user to confirm before going on.
   If no candidate is eligible, explain why and stop.
6. Create the branch `<type>/<number>-<slug>` from `origin/main`
   (`git switch --no-track -c <type>/<number>-<slug> origin/main`, so that `main` is not its
   upstream): `<type>` is the commit type that fits the
   issue (`feat`, `fix`, `docs`, `build`, `ci`, `chore`…), `<slug>` 2 to 4 English words in kebab-case.
7. Summarise the issue: goal, "Contenu", "Hors contenu", scenarios (`## Ce qui change`, or
   `## Critères d'acceptation` in the former format). If it is unclear or too big,
   say so instead of guessing (and propose a comment for the issue).
