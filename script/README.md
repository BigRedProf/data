# Script Directory

This directory contains only the genuinely complex, multi-step scripts for this
repository. The simple verbs (`restore`, `build`, `test`, `verify`, `clean`,
`pack`) are defined directly in `Taskfile.yml` — Task is the orchestration
layer, and the repository does not maintain a general-purpose PowerShell build
framework.

## Scripts

| Script                  | Invoked by        | Purpose                                                                    |
| ----------------------- | ----------------- | -------------------------------------------------------------------------- |
| `common.ps1`            | (dot-sourced)     | Shared helpers: `Write-Step`, `Invoke-Checked`, `Test-CommandExists`, `Get-RepoRoot`, `Test-DotEnvEncoding` |
| `doctor.ps1`            | `task doctor`     | Toolchain diagnostics; checks Task, .NET, PowerShell, and `.env` encoding   |
| `pack-local.ps1`        | `task pack:local` | Packs the NuGet packages into the shared local feed, for testing sibling repositories without publishing |
| `release.ps1`           | `task release`    | Tags a version, which is the only thing that triggers nuget.org publishing in CI |
| `bootstrap/windows.ps1` | developer         | Idempotent Windows toolchain provisioning                                  |
| `bootstrap/ubuntu.sh`   | developer         | Idempotent Ubuntu toolchain provisioning                                   |

The bootstrap scripts are the narrow exception to Task-owned orchestration:
they install Task itself and therefore cannot be Task commands. This repository
ships **libraries and a CLI**, not a service: there is no Dockerfile, no
container image, and therefore no `image` or `publish` script. Sibling
repositories (`stories`, `digihouse`) have those because they deploy services.

## Publishing

Three packages are pushed to **nuget.org** by `.github/workflows/dotnet.yml`,
and only when a `v*` tag is pushed — both the NuGet login step and the push
step are gated on `startsWith(github.ref, 'refs/tags/v')`. A merge to `main`
builds and tests (`task verify`) but publishes nothing:

- `BigRedProf.Data.Core`
- `BigRedProf.Data.PackRatCompiler` — the `prc` tool that sibling repositories
  restore via their `.config/dotnet-tools.json`
- `BigRedProf.Data.Tape`

`task pack` builds them locally into `artifacts/packages`, and `task
pack:local` packs them into a shared local feed for testing against sibling
repositories; both deliberately cannot push, so nothing local can release a
package by accident. `task release` (`script/release.ps1`) is what actually
triggers a release — it tags the commit, and that tag is what CI publishes
from.

This repository is the base of the BigRedProf stack — `content`, `stories`, and
`digihouse` all consume these packages — so a breaking change here ripples
outward.

## Conventions

- These scripts are invoked by Task in their own `pwsh -File` process, so a
  thrown error propagates as a non-zero exit code. Do not chain them in-process.
- Paths are resolved from `Get-RepoRoot`, never hard-coded.
- Environment comes from the `.env` files, which Task loads before invoking a
  script. Scripts do not load `.env` themselves.

## The .env files MUST be UTF-8

Task's dotenv parser reads UTF-8 only, and on a malformed file its error message
**echoes the file's contents** — so a UTF-16 `.env.local` would leak anything it
holds into the console and any captured log.

This is easy to hit by accident: **Windows PowerShell 5.1's `>` and `>>`
redirection writes UTF-16**. Use pwsh 7, or write the file explicitly:

```powershell
[IO.File]::WriteAllText('.env.local', "KEY=value`n", (New-Object Text.UTF8Encoding $false))
```

Because Task parses these files at startup, it fails *before* it can run any
task — so `task doctor` cannot diagnose this. Run doctor directly instead:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File script/doctor.ps1
```

That is the escape hatch for a repository whose `.env` files stop Task running
at all. `Test-DotEnvEncoding` in `common.ps1` implements the check.

## Common Utilities

`common.ps1` is intentionally versioned per-repository. The canonical source
lives at:

```text
foundation/templates/dotnet/script/common.ps1
```
