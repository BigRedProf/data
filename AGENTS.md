# Agent Instructions

This repository follows the BigRedProf development environment conventions. It
is the single source of shared instructions for agents and contributors;
`CLAUDE.md` imports this file via `@AGENTS.md`.

`BigRedProf.Data` is the base library of the BigRedProf stack — the sibling
`content`, `stories`, and `digihouse` repositories all consume its published
packages. Changes here ripple outward, so treat public contracts carefully. The
domain concepts (bit, code, schema, datum, pack rat, pied piper, trait, flex
datum, tokenizer, tape) are defined in `README.md`; design notes live under
`docs/`, starting with `docs/ontology-draft-datum.md`.

---

## Authoritative Coding Standards

All formatting, organization, naming, nullability, defensive programming, and
structural code-style rules are defined in `CODING_GUIDELINES.md`, which is the
authoritative source of truth. If anything here conflicts with it, follow
`CODING_GUIDELINES.md`.

---

## Standard Commands

This repository is driven by [Task](https://taskfile.dev). Task is the
orchestration layer and loads the layered environment (`.env.local` then `.env`)
on every invocation, so no shell setup is needed — commands work in a fresh
process for humans and agents alike.

```powershell
task build      # fast inner loop (restore once, then build)
task test       # unit tests, no rebuild
task verify     # everything required before merging — the success criterion
task clean
task doctor     # toolchain/version diagnostics
task pack       # build the NuGet packages locally
```

List everything with `task --list`.

`verify` is the canonical success criterion. It is fast by design (build +
unit tests).

---

## Pull Requests

An automated reviewer (Codex) comments on every pull request, usually within a
minute or two of it opening. **Read that review before calling a pull request
ready, and before merging.** It posts inline review comments rather than a
status check, so nothing blocks on it by default.

Ask two things, in this order. Whether it has reviewed at all:

```bash
gh api repos/BigRedProf/data/pulls/<number>/reviews   --jq '.[] | select(.user.login | test("codex")) | "\(.state)
\(.body)"'
```

and then what it found:

```bash
gh api repos/BigRedProf/data/pulls/<number>/comments   --jq '.[] | "\(.path):\(.line)
\(.body)"'
```

Both, and in that order, because **an empty findings list means nothing on its
own**: it reads identically whether the review was clean or has not arrived
yet. Only a submitted review tells the two apart. Treating silence as approval
is the exact mistake this section exists to prevent.

This is not ceremony. Across the v1 ontology work it caught, on four separate
pull requests, defects the tests could not: a wire format that quietly became
incompatible, an immutable type handing out its own backing array, a package
that could not be built from a clean checkout, and a release script that would
publish a version different from the tag it confirmed. Twice the finding was in
a path local testing structurally could not reach, because the machine's state
was hiding it.

Address each finding or say why not, then resolve the thread. `main` requires
conversation resolution, so an unread review blocks the merge button rather
than being merged past.

Data specifics:

- The build **target** is `src/Data.sln`. Note the solution lives under `src/`,
  not at the repository root.
- Tests are real and substantial: `task test` runs `tests/Core.Test`,
  `tests/PackRatCompiler.Test`, and `tests/Tape.Test`. The solution stays under
  `src/` and reaches sideways into `tests/`, so discovery still follows from
  `TARGET` in `Taskfile.yml`.
- There is **no container image** here — this repository ships libraries and a
  CLI, not a service, so there is no `image` or `publish` task.
- Three packages are published to **nuget.org** by CI, and only when a `v*` tag
  is pushed: `BigRedProf.Data.Core`, `BigRedProf.Data.PackRatCompiler` (the `prc`
  tool that sibling repos restore), and `BigRedProf.Data.Tape`. Merges to `main`
  build and test but publish nothing — a release is a tag, not a merge, because
  nuget.org versions are immutable and effectively permanent. The version itself
  comes from that tag via MinVer, so there is no version number to edit anywhere.
  `task pack` only builds the packages locally and deliberately cannot push.
- There is no `.config/dotnet-tools.json`, so `restore` does not run
  `dotnet tool restore`. Add both together if a local tool is ever introduced.

---

## How It Fits Together

- **`Taskfile.yml`** — the authoritative task graph. Simple verbs (restore,
  build, test, verify, clean) are defined directly here so the graph restores
  once, builds once, and tests without rebuilding.
- **`script/*.ps1`** — only genuinely complex, multi-step behavior (`doctor`).
  Task invokes these in their own process.
- **`.env`** (committed) / **`.env.local`** (gitignored, wins) — per-developer
  environment preferences such as configuration. The authoritative build
  **target is in `Taskfile.yml`**, not in `.env`, so everyone verifies the same
  projects.

Do not reintroduce a general-purpose PowerShell orchestration layer; Task owns
orchestration.

---

## Expedition feedback

While implementing [Data v1](https://github.com/BigRedProf/data/issues/114)
or trying it in Digihouse or Brain, capture awkward APIs, workarounds and
design ideas in the [suggestion box](https://github.com/BigRedProf/data/issues/130).
Include a small example and a link to the task or test. If you cannot post,
include the observation in your handoff. Continue when safe. Flag blockers and
risks to correctness or stored data on the owning task immediately.

## The MIKE Issue Dispatcher

For [Expedition 1](docs/expedition-v1.md), check the active route in
[WORKFLOW.md](WORKFLOW.md) before applying labels. The team dispatcher can
claim a fully scoped issue as soon as it has `owner:cousin-claude` alone.
Never rely on the absence of `ready` to keep a draft assignment idle.

### Legacy dispatcher only

A scheduled worker on Russell's machine MIKE picks up issues in this repository
on its own. Every five minutes it looks for an open issue labeled **both**
`ready` and `owner:cousin-claude` and not `needs-russell`, claims one, and runs
a single bounded headless Claude Code session against a fresh clone. The worker
opens a pull request, posts a checkpoint comment, and removes the labels. It
never merges, releases, tags or publishes — `git tag`, `task release`,
`task pack` and `dotnet nuget` are denied to it outright, because a `v*` tag
here publishes to nuget.org permanently.

The labels are the whole contract. An issue with no `ready` label is never
touched, so labeling one is the only way to start work, and parking one as
`needs-russell` is the way to stop it.

**One worker serves several repositories.** The same installation also serves
`BigRedProf/content`, through a single scheduled task, a single lock and a
single claim, so there is never more than one worker running anywhere. Each
repository gets its own clone and a worker is refused if the clone's `origin` is
not the repository it was started for. The repositories are polled round-robin,
so a queue in one cannot starve another.

The source of truth is `script/cousin-claude.ps1` **in the content repository**,
not here, precisely so the two cannot drift into two racing workers. Its header
documents the design; `BigRedProf/content#11` and #94 carry the pilot evidence.

### Stopping and recovering it

These commands affect every repository the dispatcher serves, this one and
content alike. Run them from a content checkout:

```powershell
task dispatch:status
```

```powershell
task dispatch:disable
```

```powershell
task dispatch:enable
```

`disable` stops new work from starting; a worker already running finishes its
session. `uninstall` removes the scheduled task and keeps state and logs. With
no content checkout to hand, the installed copy does the same thing:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.bigredprof\dispatcher\cousin-claude.ps1" -Action Disable
```

To stop just this repository, remove `BigRedProf/data` from the `$Repos` table in
the source script and re-run `task dispatch:install`; content keeps running.

Recovery needs no intervention. A tick that finds a claim it did not write knows
the tick that wrote it is dead, confirms the recorded process has stopped before
touching anything, and then judges the run by what the worker actually left
behind. A worker still running is left alone until its claim expires. A run that
failed twice parks its issue as `needs-russell` rather than retrying forever. The
decision log is `%USERPROFILE%\.bigredprof\dispatcher\logs\dispatcher.log`,
and one record per run is in `runs.jsonl` beside it.

---

## Notes

The canonical/shared version of common PowerShell utilities lives in the
BigRedProf foundation repository:

```text
foundation/templates/dotnet/script/common.ps1
```

Each repository contains its own versioned copy under `script/common.ps1` so
repositories can evolve independently.
