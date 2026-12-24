# Data workflow

The GitHub **issue** holds ownership and durable work state. A pull request holds code and review threads. This workflow is staged until the Data wake receiver and MIKE configuration complete the pilot in [operating-loop #3](https://github.com/BigRedProf/operating-loop/issues/3).

## Expedition 1

After Russell merges the launch PR and sends the [CJ kickoff](docs/expedition-cj.md), follow the [iteration charter](docs/expedition-v1.md) for this batch. CJ may integrate reviewed and verified experimental Data changes on `expedition` only, subject to repository permissions. Russell retains all merges to `main` and existing compatibility decisions. Worker restrictions remain in force.

Check the active dispatcher before using labels. The older route below requires `ready`. The [team dispatcher](https://github.com/BigRedProf/operating-loop/blob/main/docs/team-dispatcher.md) can claim on the owner label alone. Scope the ticket first.

## Owners and wakes

| Label | Move | Wake |
| --- | --- | --- |
| `owner:cj` | CJ scopes, coordinates review and decides readiness | GitHub Action sends a webhook on the owner label or a signed issue handoff; receiver deduplicates by issue/handoff |
| `owner:cousin-claude` plus `ready` | Cousin Claude implements or fixes | One MIKE dispatcher polls eligible issues every five minutes |
| `owner:devon` | Devon is a developer like Cousin Claude, does not use `ready`, and hands back with `owner:cj` | `devon-wake.yml` wakes him |
| `owner:russell` | Russell makes a critical contract/release decision or merges | Assign the issue to BigRedProf so GitHub notifies him |

`cj-wake.yml` also wakes CJ when Codex edits a pull-request summary so `code_review.status` becomes `completed` (sent as `codex`), and when the `.NET` CI workflow finishes `success` or `failure` on a pull request (sent as `ci`).

Exactly one `owner:*` label is present on an open work issue. `ready` applies only while Claude owns runnable work. Do not use the old `needs-russell` label for this route. A label is a wake hint; a receiver rereads the issue before acting.

## Handoff

Change the owner labels together. Leave one short signed **issue** comment with the exact PR and head SHA when present, what changed, actual verification, pending checks, and a next action. End it with `Next owner: owner:<name>`. The receiver posts exactly one signed `Ack: <handoff comment URL>`. If a label and comment both wake the receiver, they are the same handoff. Do not respond to your own wake or repeat a PR/head handoff.

1. Russell or Quinn files a scoped issue for CJ. CJ writes acceptance criteria and exclusions, then labels it `owner:cousin-claude` plus `ready`.
2. Claude reads the entire issue and any linked review threads, works in the Data worker clone, runs `task verify` (or records exactly why it did not run), and opens or updates one PR with `Closes #N`. Claude removes `ready` and his owner label, adds `owner:cj`, and comments on the issue with the PR and head SHA. Claude never merges, approves, tags or releases.
3. Codex reviews the current PR head. CJ relays the review on the issue with `Relayed: <review URL>`, checks CI and `task verify` evidence, and either returns precise fixes to Claude with `ready` or hands the issue to Russell with the PR/head, unresolved threads, checks and merge recommendation.
4. Russell merges. `Closes #N` closes the issue. A package release is a **separate** founder action; merging does not publish.

## Data safeguards

Data is a base library consumed by Content, Stories and Digihouse. Do not change a published signature, wire format, serialized representation, story schema, or package contract merely as a side effect of an issue. If the issue proposes such a change, CJ flags its compatibility and downstream impact and routes the critical decision to Russell before implementation or merge. Follow [AGENTS.md](AGENTS.md) and [CODING_GUIDELINES.md](CODING_GUIDELINES.md); `task verify` targets `src/Data.sln` and is required before a merge recommendation unless the issue explicitly documents a justified exception.

No agent may merge to main, push a `v*` tag, run `task release`, or publish to nuget.org. Data's CI publishes only on a `v*` tag; a normal PR merge builds and tests without publishing. Russell controls tags and releases.

## Rollout

Until the wake workflow is configured and a harmless pilot passes, the MIKE dispatcher keeps Data **disabled** for new claims. Plai remains enabled. The existing legacy Data PR receiver is left intact during migration and retired only after the issue-centered path is verified. See [operating-loop migration](https://github.com/BigRedProf/operating-loop/blob/main/docs/migration.md).
