# Contributing

How to prepare a development environment from a fresh clone, so that `scripts/check all` and the
Git hooks pass. Install the tools with any method you like: this page says what is required and
how to check it, not how to install it on a given system.

The working conventions (issues, branches, commits, contract steps) are in [AGENTS.md](AGENTS.md):
they apply to humans and agents alike.

## Prerequisites

The versions are only written in the files they come from: read them there.

| Tool | Version | Installation |
|---|---|---|
| .NET SDK | `sdk.version` in [`global.json`](global.json) (`rollForward: latestFeature`: same major and minor version, same or later feature band) | [.NET download](https://dotnet.microsoft.com/download) |
| Node, with npm | major version in [`web/.nvmrc`](web/.nvmrc), enforced by `engines` in [`web/package.json`](web/package.json) | [Node.js download](https://nodejs.org/en/download) |
| gitleaks | ≥ 8.19 (older versions lack the `gitleaks git` subcommand) | [gitleaks installation](https://github.com/gitleaks/gitleaks#installing) |
| bash | ≥ 4.4 (the `pre-commit` hook uses `mapfile -d`) | [GNU Bash](https://www.gnu.org/software/bash/) |
| Git | ≥ 2.31 (diffview reads the Git directory with `rev-parse --path-format`; the hooks need ≥ 2.9 for `core.hooksPath`) | [Git download](https://git-scm.com/downloads) |

The `security-scan` step also needs network access: it queries the NuGet and npm vulnerability
databases.

## Checking the environment

Run these commands from the repository root:

```sh
dotnet --version        # an error means no installed SDK matches global.json
node --version          # major version must match web/.nvmrc
npm --version           # some systems package npm separately from Node
gitleaks version        # >= 8.19
bash --version          # >= 4.4
git --version           # >= 2.31
```

The tool that runs is the first one found on the `PATH`, which is not always the one you just
installed (several versions side by side, a `PATH` inherited from another system…).
When a version is wrong, check which executable is resolved:

```sh
command -v dotnet node npm gitleaks bash git
```

Symptoms of a wrong tool on the `PATH`:

- .NET: `scripts/check` and the `pre-commit` hook (when C# files are staged) fail with
  "A compatible .NET SDK was not found": the `dotnet` found first does not have the SDK required
  by `global.json`.
- Node: `npm ci` fails with `EBADENGINE` (`web/.npmrc` sets `engine-strict`). When `web/node_modules`
  is already installed, `npm ci` does not run, so nothing checks the Node version: the web tools
  (Vite, Vitest, ESLint) may fail or behave differently. Check `node --version` first.
- bash: the `pre-commit` hook fails on `mapfile`. Some systems ship an older bash by default
  (macOS ships bash 3.2): put a recent bash first on the `PATH`.

## First steps

```sh
scripts/install-hooks   # once per clone
scripts/check all       # every contract step, in the contract order
```

`scripts/check` installs `web/node_modules` itself (`npm ci`) when it is missing or older than
`web/package-lock.json`. Run a single step with `scripts/check <step>`
(`format`, `build`, `static-analysis`, `test`, `security-scan`).

`scripts/diffview <arguments>` builds and runs diffview from the sources of the current checkout,
on the Git repository of the current directory (e.g. `scripts/diffview check`): this repository's
contract is checked with it rather than with an installed diffview.

## Web view

`web/dist` (`npm run build` in `web/`) is embedded in the diffview binary when it is built: build
`web/` first, then diffview. A .NET build without `web/dist` still works; its view only says that the
frontend is not built. `scripts/check build` runs the .NET build before `npm run build`, so the
binary it produces may embed an older `web/dist`.

To work on the view with live reload, run diffview and Vite side by side:

```sh
scripts/diffview --no-open <branch>   # the API on http://127.0.0.1:4280
cd web && npm run dev                 # the view on http://localhost:5173, /api relayed to port 4280
```

Vite relays `/api` to port 4280 (`web/vite.config.ts`): keep diffview on its default port.

## Git hooks

`scripts/install-hooks` points `core.hooksPath` at `.githooks/`: the hooks stay versioned, so an
update is picked up without reinstalling. They give feedback in seconds; they do not replace
`scripts/check all` nor the CI.

- `pre-commit` checks the formatting of the staged files, then scans the staged changes for secrets
  with gitleaks. gitleaks is therefore required for **every** commit, not only for `security-scan`.
- `commit-msg` checks the commit convention (see [SPEC-V1.md](SPEC-V1.md)), with the same script as
  the CI.

Limits and exceptions:

- The formatting is checked on the working tree, not on the index: with a partially staged file
  (`git add -p`), the unstaged part is checked too.
- Merge commits and `fixup!`/`squash!`/`amend!` commits skip the commit convention check
  (the CI still rejects the latter in a pull request: fold them with `git rebase --autosquash`).
- Bypass the hooks once with `git commit --no-verify`. This also skips the secret scan of the
  staged changes: run `scripts/check security-scan` before pushing, as a pushed secret is leaked.
- Uninstall them with `git config --unset core.hooksPath`.

## Mutation testing

Coverage says which code the tests execute; mutation testing says whether they would notice an
error in it. `scripts/mutation [base]` (default `origin/main`) runs [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction/)
(local tool pinned in [`.config/dotnet-tools.json`](.config/dotnet-tools.json)) on the lines added or
modified in the C# files of `src/` since the merge base with `base`, committed or not (untracked files
are left out; lines only deleted give nothing to mutate). A mutation is tested only when the code it
changes lies entirely within those lines: one of a whole statement or block that is only partly
changed is left out (`Ignored`). `scripts/mutation --patterns [base]` prints the spans given to Stryker
without running it.
It takes minutes and is not a contract step: there is no threshold, and it only fails when Stryker
cannot run. No workflow runs it: `/finish` (`.opencode/commands/finish.md`) runs it once per task,
after the first passing `scripts/check all` and before the review and the pull request, and the pull
request gives the score and the mutants accepted with their reason. It is not run again after later commits.

The output gives the score and one line per mutant the tests did not detect:

```
| src/Diffview/Program.cs:59 | Survived | Equality mutation | > 1 |
```

Stryker changed line 59 of `Program.cs` (here, a comparison became `> 1`) and every test still
passed: no test depends on that behaviour. `NoCoverage` means no test executes that line at all.
Either add a test that fails with the mutation, or accept the mutant when the change is
not observable (a log message, an equivalent expression). The HTML report
(`artifacts/mutation/reports/mutation-report.html`) shows each mutant in its source.

## Releasing

Tag a commit of `main` and push the tag: `git tag v0.1.0 && git push origin v0.1.0`.
The `release` workflow ([`.github/workflows/release.yml`](.github/workflows/release.yml)) then
publishes the GitHub Release: one self-contained binary per platform, `SHA256SUMS` and a provenance
attestation. The tag sets the version (`<Version>` in `Directory.Build.props` is only the version of
local builds); a suffix such as `v0.1.0-rc.1` gives a pre-release.

Check a downloaded binary with `sha256sum --check --ignore-missing SHA256SUMS` and
`gh attestation verify <binary> --repo kbml48/diff-viewer`.

## Platforms

The CI runs every contract step on Linux and on Windows (Git Bash). Other platforms are not tested,
but should work when the prerequisites above are met.
