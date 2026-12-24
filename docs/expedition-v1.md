# Expedition • Data v1, iteration 1

**Bring Russell a working Digihouse migration and the evidence to judge it.** CJ owns the outcome across repositories. The first successful storage test, a stack of PRs and an implementation plan are intermediate milestones. Run the entire experiment through restoration and a second consumer.

[Progress on #114](https://github.com/BigRedProf/data/issues/114) · [Suggestion box #130](https://github.com/BigRedProf/data/issues/130) · [Rehearsals](expedition-rehearsals.md) · [Library v1](library-v1.md)

## How CJ keeps work moving

After Russell merges the launch PR and sends the kickoff, read the latest issue state, open PRs, repository instructions and current branch tips. Resume any existing work before assigning more. Record the starting commits. Create or reuse Data's `expedition` branch from the approved baseline. Never reset another person's work.

1. Start with [#125](https://github.com/BigRedProf/data/issues/125). Give other available developers independent fixtures or provider work. Split the table below into bounded issues as needed. Reuse existing issues and PRs. Keep each issue's owner, base, expected result, verification and exclusions explicit.
2. Whenever a design question might stop progress, leave one short example in [#130](https://github.com/BigRedProf/data/issues/130), link the work item, choose a reversible approach and continue. Document the consequence and a test. If a worker cannot post, CJ carries the note forward. Do not wait for a response to a suggestion.
3. A real permission boundary, unavailable tool or unsafe operation blocks only the affected step. Record the smallest decision or missing capability and CJ's recommendation. Use a fixture, isolated prototype, another authorized executor or independent work. Keep unresolved items visible. Never report a substitute as the real check.
4. At every wake, reconcile current issue, branch and PR state. Deduplicate repeated notifications by issue and commit. Advance the next eligible item before ending a handoff. If all runnable work is in flight, record the next wake or concrete follow-up and its owner. A parked label alone does not ensure another wake.
5. Return one integrated demonstration, remaining gaps and a ranked list of lessons for iteration two. Continue after the first successful demo until each row has evidence or a specific external blocker and all feasible alternatives have been tried.

## Dispatch and integration

The [Data workflow](../WORKFLOW.md) applies with the narrow iteration exception below. Check the active [Operating Loop](https://github.com/BigRedProf/operating-loop) before assigning. The [team settings](https://github.com/BigRedProf/operating-loop/blob/main/config/dispatcher.json) and older repository guidance describe different rollout stages. A merged settings file does not prove what MIKE is running.

- Prepare the full ticket **before** applying any owner label. The newer worker can claim on `owner:cousin-claude` alone. The legacy worker also requires `ready`. Follow the verified active route. Use one owner, one MIKE worker, the existing signed handoff and one acknowledgment per handoff. Check the first pickup and return. No dispatcher, webhook or credential changes are part of this launch.
- The checked-in default base for Data is `main`. A main-based worker can do independent work against that base. CJ retargets eligible Data work to `expedition` before integration and checks the actual diff, head and combined result again. For dependent work use an authorized branch-aware developer from the recorded expedition tip. Never ask the worker to violate its fixed base, push to integration or merge. If necessary, keep a tested stack of dependent feature branches and record the exact checkout order.
- **Data only.** For this iteration, CJ may integrate reviewed, verified work into the non-release `expedition` branch where permissions allow. This exception replaces the per-item founder merge step only for that branch. Check current-head CI and `task verify`, read review findings and resolve them. If automated review never arrives, mark it missing and obtain independent review of the exact head for experimental integration. Recheck late findings. Preserve the ordinary review rules for the final PR to `main`. If integration rights are unavailable, exercise the combined heads in a disposable checkout and retain the stack.
- Existing published signatures, formats, package contracts and persisted schemas retain their approval rules. Use internal prototypes, adapters and new disposable fixtures for unsettled designs. Keep tentative formats out of existing stores. Only Russell merges to `main`. No releases, tags, public packages, deployments, production writes, real customer data or destructive migrations.
- Follow each consumer's own rules. [Digihouse](https://github.com/BigRedProf/digihouse/blob/main/AGENTS.md) retains Russell's story/event and fold authority and Quinn's Work Batch sign-off. Reuse existing semantics and read paths. Isolate proposals before any restricted change, include rollback, and continue the migration harness and permitted work. No Data permission transfers to another repository. Check actual dispatcher coverage before assigning Digihouse or Brain. Use a direct authorized developer or a local consumer harness if unavailable.

The checked-in team configuration lists Data and Digihouse, but omits Brain. It specifies a 40-minute worker session and a shared daily cap of 12 sessions. Verify actual coverage and capacity. Give Claude one bounded issue at a time and use confirmed independent routes for other work. After a cap or timeout, preserve the checkpoint and reassign or record the next eligible window. Never raise limits as part of this batch.

## Work queue

The short IDs below are planning references. CJ can split or reorder work by dependency. For every assignment name the input commit, expected observable behavior, test command, exclusions and next owner. Use the existing provider conformance tables as test specifications.

| Work | Depends on | Deliverable and proof |
| --- | --- | --- |
| A1 • Core [#125](https://github.com/BigRedProf/data/issues/125) | Baseline | Ordinal TextTrail equality, token lookup and unchanged packing. |
| A2 • Log [#121](https://github.com/BigRedProf/data/issues/121) | Baseline | Internal contracts and reference memory Log. Test authority, offsets, arbitrary-bit prefixes, independent readers and replica-bound integrity. |
| A3 • Vault [#121](https://github.com/BigRedProf/data/issues/121) | Baseline | Reference Vault and shared verification. Exercise partial bytes, duplicate deposits, removal and failure outcomes. |
| A4 • Fixtures [#120](https://github.com/BigRedProf/data/issues/120) | Baseline | Independent expected results and deterministic failure points. Inventory legacy Digihouse reads, writes and dependencies in parallel. |
| B1 • Disk Log | A2 | Atomic append, restart, fencing, interrupted rollover and copying. Report the failure model and limits of the evidence. |
| B2 • Disk Vault | A3 | Bounded streaming, private staging, verified publication, duplicate races and recoverable cleanup. |
| B3 • Stories [#122](https://github.com/BigRedProf/data/issues/122) | A2 | Typed Scribe and Storyteller, following, resume, 1,000 bits for 1,000 Booleans and legacy fixture comparison. |
| B4 • Libraries | A2, A3 | Resolve handles, explicit copy bindings and ambiguous or offline cases from [Library v1](library-v1.md). |
| C1 • Chronicles [#123](https://github.com/BigRedProf/data/issues/123) | A1, B3 | Genesis, token replay, Drafts, both publication overloads, virtual readers and bookmarks. |
| C2 • Recording and projections | C1, A3 | Record through Destroy, shared claims, restart-safe application projections and lost-reply recovery. |
| C3 • Preservation [#126](https://github.com/BigRedProf/data/issues/126) | B1, B2, B4, C2 | Copy, resume, verify and restore, then a minimal managed-copy inventory. Keep single-copy operations independently usable. |
| D1 • Digihouse | A4, C2, then C3 | Migrate an isolated working copy. Demonstrate the full application flow below, reopen after process loss, compare with the baseline and exercise rollback. |
| D2 • Brain | C2, then C3 | Use the same Data revision in a second consumer. Import synthetic content, restart, retrieve, restore independently and compare exact content. |
| E • Rehearsal and review | All | Run the [failure matrix](expedition-rehearsals.md) on integrated heads and prepare reproducible demos, review PRs and a recommendation. |

Use [Log](durable-log-v1.md), [Vault](vault-v1.md), [Story](story-v1.md) and [Chronicle](chronicle-v1.md) as the baseline. Start in memory and repeat against disk. Defer automatic batching, distributed election, S3 and fleet-wide destruction orchestration. Honor known destruction decisions now.

## What counts as a migration

Inventory every affected Digihouse persistence path. Map each to its replacement or record a specific gap. Use an isolated copy of the application, synthetic legacy inputs, fresh stores and a pinned local Data dependency. Preserve original stores and the old dependency path. Compare replayed state, ordering, ownership and exact media content. Verify rerunning migration does not duplicate effects. Exercise registration, a simulated purchase, placing a good, recording and hanging a photograph, a home video and a 3D keepsake. Restart, restore onto clean storage, reopen the house and perform a new write under test authority. Switch back to the untouched baseline and verify it still opens.

Run each repository's checks, including actual Unity compilation and relevant player tests where affected. Report skipped WebGL or device validation explicitly. Exercise Brain through its real CLI where available. Keep tests offline and prevent external sends, billing or production connections. Record exact dependencies and one reproducible checkout and run sequence. A stand-in harness is partial evidence.

## One phone-sized progress report

CJ maintains one editable progress comment near the top of the active discussion on [#114](https://github.com/BigRedProf/data/issues/114). Link it from the issue body if permitted. Refresh on meaningful transitions and before a long pause. Keep routine detail on child issues. Use this format.

> **Expedition 1 · updated [Pacific time]**
>
> **Working** — [last demonstrated behavior and evidence link]
>
> **Now** — [current owner and next result]
>
> **Next** — [queued item or wake]
>
> **Russell** — None, or [specific decision, recommendation and consequence]
>
> **Review** — [integration heads, test results and #130]

At handback, link each repository's candidate, last tested head, restore evidence, known failures, provisional decisions and suggested changes. Distinguish completed work from open approvals. Keep the handback reproducible even if every agent session ends.
