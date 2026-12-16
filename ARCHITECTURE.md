# Architecture — diffview V1

How the V1 of `SPEC-V1.md` is built: components, shared model, boundaries and invariants.
`T<n>` and `Q<n>` are the V1 milestone tasks that implement each part (prefix of their GitHub issue
title). An implementation that has to depart from this document updates it in the same PR and justifies the change in the commit message.

## Components and data flow

```
CLI (Program, System.CommandLine)          parses arguments, maps everything to ExitCodes
 │
 ├─ GitRunner (Diffview.Git)               the only class that runs Git (T2)
 │   └─ ReviewRange.Resolve                branch, base, merge-base, git-common-dir (T3)
 │       ├─ ChangedFileReader → ChangedFile[]   merge-base..tip (T4)
 │       └─ CommitReader      → Commit[]        merge-base..tip, no merges (T5)
 │
 ├─ Review (Diffview.Model)                range + files + commits + read-only repository access (T6)
 │   └─ analysis registry (Analyses.cs)    IAnalysis[] ── Run(review) ──► AnalysisResult[] (T6…T14)
 │       └─ Verdicts.From(results)         Fail if at least one Failure finding, else Pass (T6)
 │
 └─ consumers of the results (siblings, each in its own namespace)
     ├─ `check` (CLI + Diffview.Output)    text; the CLI maps the verdict to exit code 0 / 1 (T6)
     ├─ `summary` (CLI + Diffview.Output)  text, or `--json` (SummaryDto), exit code 0 (T16)
     ├─ `report` (CLI + Diffview.Report)  `--schema` (T13), `--template` from DiffviewConfig (T15)
     └─ server (Diffview.Server)  /api/summary (= SummaryDto from Output), /api/diff, /api/commits (T20–T22)
         └─ web/ (React SPA, embedded in the binary)  renders the JSON, computes nothing (T23–T29)
```

A command builds the `Review` once, runs every registered analysis on it, then hands the results to
an output. `init` (T18, T19) is the exception: it needs no range and only writes files of the working tree.

## Shared model

All model types are immutable records with `IReadOnlyList` collections; analyses never mutate them.

| Type | Namespace (issue) | Role and fields |
|---|---|---|
| `ReviewRange` | `Diffview.Git` (T3) | What is reviewed. `Branch` (name shown, `HEAD` if detached), `BranchSha` (tip), `BaseName` (shown and written in the report), `BaseSha`, `MergeBase`, `GitCommonDir` (absolute, shared by worktrees). |
| `ChangedFile` | `Diffview.Git` (T4) | A file changed in `MergeBase..BranchSha`. `Path` (new path, `/` separators), `OldPath` (renames only, else null), `Status` (`Added`, `Modified`, `Deleted`, `Renamed`), `Additions`, `Deletions` (0 for pure renames and binaries; a submodule counts its "Subproject commit" lines), `IsBinary`, `NewBlobSize` (bytes, null when deleted or for a submodule), `IsLockfile` (file name in the standard list, defined once in `Lockfiles`). |
| `Commit` | `Diffview.Git` (T5) | A non-merge commit of the range, oldest first. `Sha`, `Title`, `Body` (without trailers), `Trailers` (`Key`, `Value`, in order, repeated keys kept), `Files` (`Path` after rename, `Additions`, `Deletions`). |
| `IRepositoryReader` | `Diffview.Git` (T6) | Read-only access for analyses: `ReadFileAt(sha, path)` (e.g. `.diffview.yml` at `BaseSha`) and `ReadCommonDirFile(relativePath)` (e.g. `diffview/<sha>.json`); both return null when absent. Faked in unit tests. |
| `Review` | `Diffview.Model` (T6) | Input of every analysis: `Range`, `Files`, `Commits`, `Repository` (`IRepositoryReader`). Built by `Review.Load(git, branch, baseRef)`. |
| `IAnalysis` | `Diffview.Model` (T6) | `Id` (stable kebab-case, e.g. `volume`, used in JSON) and `AnalysisResult Run(Review review)`. |
| `AnalysisResult` | `Diffview.Model` (T6) | `Id`, `Findings`, `Details` (analysis-specific record serialised as is in JSON, null if none). |
| `Finding` | `Diffview.Model` (T6) | `Severity`, `Message` (one line, for humans), `Path` (optional, Git path). |
| `Severity` | `Diffview.Model` (T6) | Display order of findings: `StrongWarning` (control files), `Failure` (fails `check`), `Warning` (critical points, volume 🟠), `Info`. Critical points also head the file list of the web view (#170). |
| `Verdict` | `Diffview.Model` (T6) | `Pass` or `Fail` (`pass` / `fail` in JSON); `Fail` if and only if a `Failure` exists, computed by `Verdicts.From(results)` (an enum has no static method). |
| `DiffviewConfig` | `Diffview.Configuration` (T12) | `.diffview.yml` read at `BaseSha`: `Version` (1), `Steps` (`Name`, `Command` or `SkipReason`), `RequiredSteps` (steps not skipped, plus `code-review`; all six if invalid). Reading returns the config or a list of errors, never throws. |
| `ExecutionReport` | `Diffview.Report` (T14, T15) | The agent's report, validated by `report.schema.json` (T13): `Diffview` (1), `Sha`, `Base`, `Agent`, `Steps` (`Name`, `Status`, optional `Command`, `DurationMs`, `Log`, `Summary`). Read from `<GitCommonDir>/diffview/<BranchSha>.json`. |

## Locations

One .NET project, `src/Diffview` (CLI and server, one single-file binary), and one test project,
`tests/Diffview.Tests`. Folders and namespaces match: `src/Diffview/Git/` is `Diffview.Git`.

| Folder (namespace) | Content |
|---|---|
| `src/Diffview/` (`Diffview`) | `Program`, `ExitCodes`, one class per command (`InitCommand`, …) |
| `src/Diffview/Git/` | `GitRunner`, `ReviewRange`, readers of files and commits, `Lockfiles`, `IRepositoryReader` and its Git implementation, unified diff parser (T21) |
| `src/Diffview/Model/` | `Review`, `IAnalysis`, `AnalysisResult`, `Finding`, `Severity`, `Verdict` |
| `src/Diffview/Analyses/` | `Analyses.cs` (the registry, class `Registry`: a class named `Analyses` would hide its own namespace) and one folder per analysis: `Volume` (T7), `Split` (T8), `FlaggedFiles` (T9), `Readability` (T10), `FlaggedFilesCited` (T11), `Config` (T12), `Contract` (T14) |
| `src/Diffview/Configuration/` | `DiffviewConfig` and its YAML reader (T12), shared by the `Config` and `Contract` analyses and `report --template`. Not named `Config`, so that it never collides with the `Diffview.Analyses.Config` analysis namespace |
| `src/Diffview/Report/` | `report.schema.json`, `ReportSchema` (T13), `ExecutionReport` and the template (T15) |
| `src/Diffview/Output/` | Text rendering of results (`check`, `summary`), JSON DTOs and serializer options |
| `src/Diffview/Server/` | ASP.NET Core minimal API, Host check, embedded frontend, browser opening (T20–T23) |
| `tests/Diffview.Tests/<same path>/` | Tests of a source folder mirror its path: `Analyses/Volume/` tests `src/Diffview/Analyses/Volume/` (`ReportSchemaTests.cs`, at the root, predates this rule) |
| `tests/Diffview.Tests/Architecture/` | Tests of the invariants below (Q1) |
| `tests/Diffview.Tests/Fixtures/` | Test helpers shared by several folders (exempt from the mirror rule); `Git/TestRepo.cs` predates it |
| `web/` | Vite + React + TypeScript; `web/src/api/` holds the API types and client, views live in `web/src/` |

An analysis is `src/Diffview/Analyses/<Name>/<Name>Analysis.cs` (plus its helpers in the same folder),
registered by one line in `Analyses.cs`, and tested without Git in `tests/Diffview.Tests/Analyses/<Name>/`
with hand-built `Review` values and a fake `IRepositoryReader`.

`web/dist` (`npm run build`) is embedded in the binary as resources by `Diffview.csproj` (T23); a .NET build
without `web/dist` still succeeds and serves a page saying the frontend is not built. In development,
Vite proxies `/api` to the .NET server.

## Errors and exit codes

`ExitCodes` is the only place where codes are defined: `0` success, `1` `check` failed, `2` usage or
environment error.

- **Invalid arguments → exit code `2`**: reported by the parser before any command runs, not as exceptions.
- **Exception → exit code `2`**: anything that prevents building the `Review` or running the command:
  not a repository, Git missing or failing (`GitNotFoundException`,
  `GitCommandException`), unresolvable range (`ReviewRangeException`), port in use. `Program.Run`
  catches what a command did not, prints `error: <message>` on stderr and returns `2`.
- **Invalid base configuration for `report --template` → exit code `2`**, without an exception: the command
  prints every problem (`error: .diffview.yml: <problem>`) so that they are fixed at once.
- **Finding**: anything about the reviewed branch, including a missing or invalid `.diffview.yml` at the
  base and a missing, stale or invalid execution report. Analyses do not throw for such content.
- An unexpected exception inside an analysis is a diffview bug: it propagates (exit code `2`), so a broken
  analysis can never produce a passing verdict.
- `check` returns `1` when the verdict is `Fail`, else `0`. `summary` shows the verdict but returns `0`
  whatever it is (T16): it informs, `check` gates.

## Server / web boundary

- Responses are JSON written by `System.Text.Json` with one shared `JsonSerializerOptions`
  (`Diffview.Output`): camelCase property names, enums as camelCase strings, null values written as `null`
  (stable shape). Errors use `application/problem+json`.
- The JSON contract is a set of DTO records in `Diffview.Output`, mapped from the model; `summary --json`
  and `/api/summary` serialize the same `SummaryDto` (T16, T20). `Details` is serialized by its runtime type.
- TypeScript types are written by hand in one module, `web/src/api/types.ts` (T24), mirroring the DTOs.
  They stay aligned through two checked-in samples in `web/src/api/samples/`, each checked by both sides:
  - `summary.json`: a .NET test asserts that the JSON produced for a `TestRepo` has exactly the property
    names of the sample, recursively; the web type check assigns the sample to `Widened<Summary>` (each
    string-literal union widened to `string`, since a JSON import types every string as `string`);
  - `enums.json`: the values of every serialized enum (`verdict`, `severity`, file `status`…); a .NET test
    asserts they equal the C# enum values, a Vitest test that they equal the `as const` arrays from which
    `types.ts` derives its unions.

  A renamed, added or removed field or enum value fails one side. Both sides stop at each `details`
  object, typed `unknown` in `types.ts` and narrowed by the view that reads it (T28): an analysis PR never
  edits the samples, so invariant 3 holds.
- The web view only displays: verdict, severities and order come from the API. Repository content (paths,
  messages, diff lines) is untrusted and rendered as text, never as HTML.

## Invariants

Each invariant names the test that checks it; an invariant without a test is checked by review only.
The architecture tests (`tests/Diffview.Tests/Architecture/InvariantTests.cs`) read references from the
compiled code: the compiler inlines a `const` and an enum value, so reading one is not seen as a reference.
Invariant 5 also checks that every `Diffview` namespace is covered by one of its rows.

1. **`GitRunner` is the only access to Git.** No other class starts `git` or reads `.git` internals. The one
   direct file read is the Git implementation of `IRepositoryReader`, for files under
   `GitCommonDir/diffview/`. In `src/Diffview`, only `Diffview.Git` starts processes, with one named exception:
   opening the browser in `Diffview.Server` (T20). Tests may start processes (`diffview` end-to-end).
   Test: `InvariantTests.Invariant1OnlyGitStartsProcessesExceptTheBrowserOpeningInServer` (processes only).
2. **diffview is read-only** on the reviewed repository, except `init`, which only writes `.diffview.yml`,
   `AGENTS.md` and `CLAUDE.md`. It never runs the repository's code (`GitRunner` options), except Git
   clean/smudge filters, not covered yet (#103).
   Test: none for read-only; `GitRunnerTests` checks that the diff drivers, textconv filters and signature
   program configured in the repository are not run.
3. **The registry is the only place two analysis PRs touch**: adding an analysis adds a folder and one
   line in `Analyses.cs`.
   Test: none (review).
4. **Analyses are independent**: each one reads only the `Review`, never another analysis or its result.
   Named exceptions: `Split` reuses the volume computation of `Volume` (T8), `FlaggedFilesCited` reuses the
   classification of `FlaggedFiles` (T11). Code shared more widely moves to `Model`, `Git` or
   `Configuration`.
   Test: `InvariantTests.Invariant4AnalysesDoNotReferenceEachOtherExceptTheNamedExceptions`.
5. **Dependencies follow the flow** (allowed references, checked on types, not on `using`):
   - `Git`: nothing of diffview;
   - `Model` and `Configuration`: `Git`;
   - `Report`: `Git`, `Configuration` (the template lists the required steps);
   - `Analyses`: `Model`, `Git`, `Configuration`, `Report`. The registry (`Diffview.Analyses`) references
     every analysis; an analysis namespace (`Diffview.Analyses.<Name>`) references another one only for the
     exceptions of invariant 4. Outside `Analyses`, only the registry is referenced, never an analysis;
   - `Output`: `Model`, `Git`, `Configuration`, `Report`, never `Analyses` (`Details` is serialized as an
     object);
   - `Server`: `Output`, the registry, `Model`, `Git`, `Configuration`, `Report`;
   - CLI (root namespace `Diffview`, including `ExitCodes`): everything. Nothing depends on the CLI or
     `Server`; only the CLI maps a `Verdict` to an exit code.
   Test: `InvariantTests.Invariant5DependenciesFollowTheFlow`, one case per namespace above, and
   `InvariantTests.Invariant5CoversEveryDiffviewNamespace` (the exit code mapping: review).
6. **One definition per standard list**: lockfiles (`Git`, T4), control files and critical points
   (`FlaggedFiles`, T9), commit types and vague summaries (`Readability`, T10).
   Test: none (review).
7. **The server listens on `127.0.0.1` only**, rejects foreign `Host` headers and only serves paths of
   the review (T20, T21).
   Test: `LocalServerTests` (loopback address, accepted and rejected `Host` headers, `PathsOutsideTheReviewAreNotFound`).

## Criticality map

Where reviewers of diffview's own PRs should focus. `critical` here means diffview code that influences
the verdict, exit codes or security; it is unrelated to the "critical points" diffview flags in the
repositories it reviews. The review map and the architecture tests (Q1) use these categories.
The patterns are defined once, in `scripts/review-map`, which prints the review map of a branch
(categories, files, lines) for its pull request, and with `--files` one row per file in review order
(critical, unclassified, production, test, fixture, docs-config, lockfiles); the table below explains
the patterns: change both together.
Patterns are relative to the repository root (a pattern without `/` matches the file name at any depth;
the syntax is described in the script). Rows are read in order and the **first matching row wins**;
a path matching no row is `unclassified`: the review map lists it apart, and it is reviewed as critical
until the map gets a row for it. Lockfiles (the standard list of the contract) are matched before the
table: they get a row of their own in the review map, out of the volume.

| Path | Category | Reason |
|---|---|---|
| `tests/Diffview.Tests/Git/TestRepo.cs`, `tests/Diffview.Tests/Fixtures/` | fixture | temporary repositories and test helpers |
| `web/src/test-setup.ts` | fixture | test setup |
| `web/src/**/*.test.ts`, `web/src/**/*.test.tsx` | test | Vitest tests |
| `templates/` | critical | embedded in the binary: what `init` writes, hence the rules `check` enforces |
| `src/Diffview/Diffview.csproj` | critical | decides what the binary embeds (templates, schema, frontend) and how it is published |
| `.diffview.yml`, `scripts/`, `.github/workflows/` | critical | define or run the contract steps and CI gates of this repository: a change can weaken them |
| `*.csproj`, `Directory.*.props`, `nuget.config`, `global.json`, `diffview.slnx`, `web/*.json`, `web/*.config.*`, `web/*.js`, `web/.npmrc`, `web/.nvmrc`, `web/.prettierignore` | docs-config | build and dependency settings (also flagged by diffview as dependencies) |
| `tests/Diffview.Tests/` | test | unit, integration and end-to-end tests |
| `src/Diffview/*.cs` (`Diffview`) | critical | parses arguments and maps every outcome to an exit code |
| `src/Diffview/Git/` | critical | the only access to Git; read-only and no-code-execution guarantees |
| `src/Diffview/Model/` | critical | computes the verdict |
| `src/Diffview/Analyses/` | critical | every finding, and so the verdict, comes from here |
| `src/Diffview/Configuration/` | critical | decides which contract steps are required |
| `src/Diffview/Report/` | critical | schema and reading of the execution report |
| `src/Diffview/Server/` | critical | network exposure: binding, Host check, path validation |
| `src/Diffview/Output/` | production | renders results computed elsewhere; the JSON contract of the web view |
| `web/src/api/samples/` | production | the JSON contract shared by the server and the web view |
| `web/src/`, `web/index.html` | production | displays the API; computes no verdict |
| `*.md`, `LICENSE`, `.gitattributes`, `.gitignore`, `.editorconfig`, `.github/`, `.opencode/`, `.githooks/` | docs-config | documentation, this repository's own configuration and tooling |

## Decisions

- **One project, namespaces as boundaries** rather than one project per layer: the binary is a single
  file anyway, and Q1 tests enforce the dependency rules that separate projects would give.
- **Model types in `Diffview.Git`** for what Git produces (`ChangedFile`, `Commit`) rather than in `Model`:
  `Model` depends on `Git`, never the reverse, so no namespace cycle.
- **`IRepositoryReader` instead of passing `GitRunner` to analyses**: analyses stay unit-testable without
  Git and cannot run arbitrary Git commands.
- **`DiffviewConfig` in `Configuration/`, not in `Analyses/Config/`**: `report --template` and the `Contract`
  analysis need it, and `Report` must not depend on `Analyses`.
- **Config and report problems are findings, not exceptions**, for `check` and `summary`: they must report
  every problem at once. `report --template` cannot build a skeleton without a valid config: exit code `2`.
- **Hand-written TypeScript types plus a shared sample** rather than generated types (OpenAPI, TypeGen):
  three endpoints do not justify another toolchain in the build.
- **Reflection-based `System.Text.Json`** rather than source generation: every `Details` type would have to
  be registered in one shared context, a second place where analysis PRs meet. Revisit with Native AOT.
- **An invalid configuration requires all six steps** rather than none: a broken `.diffview.yml` must not
  let a report with missing steps pass (fail closed).
- **LateApexEarlySpeed.Json.Schema validates the report** (T14): BSD-3-Clause, built on `System.Text.Json`,
  draft 2020-12 (`minContains`/`maxContains`). Rejected: JsonSchema.Net (OSMF EULA, a fee for commercial
  users), Corvus.Json.Validator (pulls Roslyn into the binary), NJsonSchema (no draft 2020-12).
- **Analysis bugs propagate** rather than becoming a `Failure`: a tool error must not read as a branch problem.
