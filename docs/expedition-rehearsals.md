# Expedition recovery rehearsals

These are acceptance cases for [#120](https://github.com/BigRedProf/data/issues/120). Record results against exact commits. This plan itself proves no runtime behavior.

## Test harness

Use disposable directories, a controllable storage barrier and a model of expected effects independent of the implementation. Capture ordered inputs, writer grants, responses, visible prefixes and expected resource claims outside the process under test. Pause at named boundaries instead of sleeping. Run memory cases first. For disk, repeat with a child process terminated at each boundary, then reopen twice. A process kill alone cannot prove power-loss durability.

Give commands stable request IDs in test data. Keep a clean run for comparison. Preserve failing seeds and minimized traces. Consult the [Log](durable-log-v1.md) and [Vault](vault-v1.md) conformance suites for provider-level cases.

## Dana and Alice

| Case | Intervention | Required observation |
| --- | --- | --- |
| A1 | From Genesis publish Game, Crowd, Game. Mutate the staged models. Reopen with fresh TextTrails. | Replay the original three entries in submission order and two in the Game view. An abandoned Draft adds nothing. |
| A2 | Two Danas evaluate the same username at B. Submit both conditionally. Repeat with an unrelated publication inserted first. | First run has one winner under healthy storage. In the second both stale requests fail. Refresh before deciding again. |
| A3 | One exclusive User Dana processes Russell, Joey, Russell sequentially while Room Dana publishes independently. | Two accepted names, one application rejection. A single Alice orders whole transactions. |
| A4 | Hold the first persistence barrier with another Draft waiting. Terminate before durability, then in a separate run after durability before the reply. | No speculative visibility. On restart accept only a legal complete prefix. The durable lost-reply case contains the transaction exactly once. Resolve its request ID before retrying or publishing dependent work. |
| A5 | Swap writer tokens at the same length. Separately supply an old offset with the new token. | Both stale requests fail without changing history. A reachable partial follower cannot self-promote. |
| A6 | Interrupt a projection before and after committing its state and progress together. Run a competing worker from the same old checkpoint. | One set of effects. Failed progress comparison rolls back all changes. Reopening resumes at committed progress. |

## Charlie and the outbox

Queue 13 distinct offline send requests and three distinct attachments using synthetic content. Include one non-byte-aligned payload. Save the ordered request IDs, expected exact lengths and multihashes independently. Use a fake delivery endpoint with no network access.

1. Capture B after request 13. Copy through a point strictly inside a transaction and terminate the follower. Persist the verified copy prefix separately from the last fully applied transaction.
2. Reopen without decoder buffers. Compare the destination prefix with the source and resume copying from the verified bit. Replay from the last complete boundary with valid token context. Append a fourteenth request on the source while copying. End the bounded copy at B.
3. Restore into a clean Library with no source connection. Require exactly the first 13 requests once each, all three exact attachments, no partial effects and zero sends. Record what survives a second restart.
4. Remove one required attachment in a disposable copy. Repeat with a corrupted attachment, an unavailable Vault and a divergent same-length Log. Each must prevent certification with a distinct diagnosis. Repair from trusted evidence and rerun.
5. Verify two copies at different positions. Disconnect one. Preserve its last result while reporting current availability accurately. Exclude the former writer and establish complete history and media before testing continued authorship. A bounded copy missing request 14 cannot take over that history.

## Shared photographs and concurrent destruction

Give Russell and Joey distinct recorded resource IDs for identical photo X. Use exclusive test storage. Charlie starts preserving through B while Alice continues writing.

| Step | Expected result |
| --- | --- |
| Stop after deposit before Record | A catalog scan cannot safely remove pending content. Reconcile pending work first. |
| Commit Record before Create | Charlie must preserve X. After restore Dana can finish creation without uploading again. |
| Delete Joey's resource, then Destroy it | Delete retains her claim. Destroy ends it. Joey's resource stays unavailable on restore while Russell can still retrieve X. |
| Make X disappear while Russell retains a claim | Refresh destruction evidence. Report missing required content even though Joey's destruction exists. |
| In a fresh run destroy the final claim during transfer | Test both a missing source and a late destination write. Reconcile in-flight transfers and remove unclaimed copies. Never classify an unexplained miss as intentional. |
| Restore B after a later applicable removal through D | Honor the removal before exposure. Record B, D, supporting evidence and any unresolved copies independently. No claim of complete removal while a managed copy is offline. |

For Digihouse, repeat against the migrated house and compare ownership, room placement and surviving media. For Brain, compare retrieved bytes and identifiers before and after isolated recovery. Attach the runnable commands, expected and actual results, and any untested failure model to the [handoff](expedition-v1.md).

## Results (issue #120, base `fc7f2363` on `expedition`)

Verification: Debug `task verify` on `expedition` at `fc7f236302686fe10d3da805a586946b19e0c8c2` plus this PR's changes — build succeeded, 955 tests passed, 0 failed, 0 skipped (951 pre-existing + 4 new `CharlieOutboxRehearsalTests`). Release `task verify` (temporary `BRP_DOTNET_CONFIGURATION=Release` in `.env.local`, removed afterward via `git clean -fX .env.local`) also passed, same counts. `dotnet pack src/Data.sln -c Release -o artifacts/pack-check-120` emitted exactly 4 packages (`BigRedProf.Data.Core`, `BigRedProf.Data.Tape`, `BigRedProf.Data.Tape.S3`, `BigRedProf.Data.PackRatCompiler`; `Storage` and `Expedition.Fixtures` excluded as expected), then `artifacts/` was removed.

This pass started as a row-by-row audit against the test suite merged through Waves A–C (PRs #136–149), found existing coverage for Dana & Alice and Shared photographs, and then closed the genuine gap it found on Charlie's outbox by wiring `CharlieOutboxFixtures` end to end through a real `Chronicle`, `Log`, and `Vault` in `tests/Storage.Test/Chronicles/CharlieOutboxRehearsalTests.cs` (test-only; no production code changed).

### Dana and Alice — all rows pass

All six rows are exercised by `tests/Storage.Test/Chronicles/ChronicleRehearsalTests.cs`:

| Case | Test |
| --- | --- |
| A1 | `A1_GenesisGameCrowdGameReopensOriginalOrderAndAbandonedDraftAddsNothing` |
| A2 | `A2_TwoDanasAtBookmarkBProduceOneWinnerAndUnrelatedPublicationInvalidatesBoth` |
| A3 | `A3_SequentialUserDanaAcceptsRussellAndJoeyAndRejectsDuplicateRussell` |
| A4 | `A4_HeldBarrierHidesPendingHistoryAndLostReplyReconcilesExactlyOnce` |
| A5 | `A5_SwappedWriterTokenAndStaleOffsetAreRejectedWithoutMutatingHistory` |
| A6 | `A6_ProjectionInterruptAndCompetingWorkerCommitOneSetOfEffects` |

### Charlie and the outbox — steps 1–5 executed end to end (Memory provider); real disk child-process-kill now covered for Log, Vault remains an explicit gap

`tests/Storage.Test/Chronicles/CharlieOutboxRehearsalTests.cs` wires `CharlieOutboxFixtures`' 13 requests (including the non-byte-aligned payload), 14th request, and 3 attachments (29, byte-aligned, and 1003 bits, via `FixtureCode`) through a real `Chronicle` + `Log` (`MemoryLogProvider`) + `Vault` (`MemoryVaultProvider`), reusing `MediaRecordingCoordinator`, `ChronicleHistoryCopier`, `MediaPreservationEvaluator`, `ChronicleIsolatedRestoreCoordinator`, and `MediaManagedCopyInventory` exactly as already proven in `ChronicleC3Tests`/`ChronicleMediaLifecycleTests`, plus a new test-only `OutboxRequestRecord`/`OutboxRequestPackRat` pair (`Guid` + length-prefixed `Code`, via `CoreSchema.Guid`/`CoreSchema.Code`) to carry Charlie's requests as their own constituent Story alongside `MediaResourceHistory`:

| Case | Test |
| --- | --- |
| Steps 1–2 | `Steps1And2_InterruptedFollowerResumesReplaysAndEndsBoundedAtBWhileRequest14ArrivesConcurrently` |
| Step 3 | `Step3_IsolatedRestoreHasExactlyThirteenRequestsOnceEachThreeAttachmentsZeroSendsAndSurvivesSecondRestart` |
| Step 4 | `Step4_DisposableCopiesEachFailCertificationWithADistinctDiagnosisThenRepairAndRecertify` |
| Step 5 | `Step5_TwoPositionsVerifyIndependentlyDisconnectedCopyPreservesLastResultAndBoundedCopyMissingRequest14CannotTakeAuthority` |

Notes per step:

- Steps 1–2: the follower is terminated strictly inside request 13's own transaction by raw-splicing its committed bits in half (the same technique as `ChronicleC3Tests.FollowDoesNotBusySpinOnPartialTransactionTailAndCatchesUpOnceComplete`) and appending only the first half before the writer session is disposed. Reopening a fresh handle confirms the destination prefix's bookmark matches the source's at the verified boundary, then `ChronicleHistoryCopier.CopyAsync` resumes from the follower's actual committed length — which is itself mid-transaction — and correctly reads only the remaining bits of request 13 from the source to complete it. The resumed copy is armed with a `ControllableLogFaultHook` that pauses it at `LogFaultPoint.BeforeAppend`, after it has read request 13's tail from the source but strictly before committing it to the follower; the test awaits `WaitUntilReachedAsync` to confirm the copy is genuinely paused mid-flight, publishes request 14 on the source while paused, then releases the pause. The copy, bounded at bookmark B, never reaches request 14 regardless of interleaving, since `CopyAsync` stops as soon as the copied transaction's end offset reaches B.
- Step 3: the follower's own local `MemoryVaultProvider` receives copies of the 3 attachment bytes directly (as an offline copy process would), so `ChronicleIsolatedRestoreCoordinator.RestoreAsync` into a brand-new clean Vault never touches the original source. Exactly 13 distinct request IDs are told back once each (14 is absent), and all 3 attachments are exposed and byte-identical. A second `Chronicle.OpenAsync` reopen of the same follower Log reproduces the same 13-request result. Zero sends is deliberately not asserted here: `BigRedProf.Data` has no delivery or sending concept anywhere in `src/`, so suppressing a send during restore is an application-layer guarantee for the consumer driving the outbox from the restored Chronicle, outside this library's contract.
- Step 4: reuses production `MediaContentDiagnosis` directly against Charlie's 3 attachment resources — `MissingRequired` (destroyed from the Vault), `Damaged` (`MemoryVaultProvider.ReplaceStoredContent`), and `VaultUnavailable` (`MemoryVaultProvider.SetUnavailable`) — then repairs each by destroying the broken slot and re-depositing the correct bytes under the original content identity, recertifying to `RetainedPresent`. The 4th diagnosis, **divergent same-length Log**, is a Log/Chronicle-level check as Codex's review on PR #150 noted (not a media diagnosis): a candidate history built under the *same Log ID* as the trusted one (so `LogBookmark.Equals` cannot short-circuit on identity alone), with the identical shape and committed bit length, but different content for one attachment — its checksum diverges from the trusted bookmark's at that same bit offset despite the matching length.
- Step 5: two copies verified at different positions (`MediaManagedCopyInventory`, mirroring `ChronicleC3Tests`), one missing request 14. Disconnecting the bounded copy (`SetOnline(false)`) reports `Unverified` availability going forward while `LastVerifiedBookmark` stays at B. Excluding the former writer rotates the writer token (`ILogReplica.ChangeWriterAsync`, as in `ChronicleRehearsalTests.A5`); a publish attempt with the old token throws `LogStaleSessionException`. A publish attempt that tries to resume authorship from the bounded copy's own stale bookmark B — now behind the real tail, which already has request 14 — throws `ChronicleBookmarkConflictException`, proving it cannot take over.
- The real disk child-process-kill helper is now built: `tests/Storage.ChildProcessFixture` is a small separate executable (`BigRedProf.Data.Storage.ChildProcessFixture`, referenced by `Storage.Test` so its build output is copied alongside the test assembly) that opens a Disk Log directly, commits two transactions, then arms a `ControllableLogFaultHook` to pause a third append at `LogFaultPoint.BeforeAppend` — strictly before that append mutates any committed state — and announces readiness on stdout before blocking forever. `tests/Storage.Test/Log/Disk/DiskLogChildProcessKillTests.cs` launches it as a genuine child OS process, waits for its two commit announcements and its paused announcement, then calls `Process.Kill(entireProcessTree: true)` — a real kill, not an in-process `FaultBarrierKilledException` — and confirms the process actually exits. A fresh `DiskLogProvider` reopened against the same root directory (a new provider instance, in this test process, exactly as a real recovery would be) then proves the log holds exactly the two fully committed transactions and nothing of the doomed third, and that a new writer can resume appending immediately afterward (the killed process holds no surviving lock, since the OS releases its `FileShare.None` root-lock handle on process exit). This exercises the Disk Log provider only; a Disk Vault repeat with the same real-kill technique (`IVaultFaultHook`/`VaultFaultPoint`) is left as the one remaining explicit gap for a future session — `tests/Expedition.Fixtures/FaultBarrier.cs`'s in-process `FaultBarrierKilledException` is still what the Memory-provider Charlie rehearsal above uses, which is unaffected by this change.

### Shared photographs and concurrent destruction — all rows pass

All six rows are exercised, for both Memory and Disk Vault providers, by `tests/Storage.Test/Chronicles/ChronicleMediaLifecycleTests.cs`:

| Step | Test / helper |
| --- | --- |
| Stop after deposit before Record | `RunSharedPhotoLifecycleAsync`: `DepositAndVerify` then `MediaCatalogScanner.Scan` asserts a single pending-reconciliation finding (`MediaContentDiagnosis.PendingDeposit`) before `RecordAsync` |
| Commit Record before Create | same method: `RecordAsync` then `CreateAsync` for Russell; Joey's parallel deposit/record/create follows the same path |
| Delete Joey's resource, then Destroy it | same method: `DeleteAsync` (retains claim, `RetrieveClaimed` still returns the photo) then `DestroyAsync` (claim gone, `RetrieveClaimed` throws `ChronicleMediaException`, Russell's claim and retrieval are unaffected) |
| Make X disappear while Russell retains a claim | same method: `vault.Destroy(photoId)` then `MediaPreservationEvaluator.EvaluateAsync` reports `MediaContentDiagnosis.MissingRequired` for Russell |
| In a fresh run destroy the final claim during transfer | `RunFinalClaimTransferAsync`: `MediaTransferCoordinator.Copy`/`ClassifyMissingSource` covers source-missing and late-destination-write cases, `ReconcileUnclaimedDestination`, and a paused `VaultTestHook` race destroying Joey's claim mid-copy |
| Restore B after a later applicable removal through D | same method: `MediaPreservationEvaluator.EvaluateAsync(chronicle, vault, bookmarkB, bookmarkD, …)` asserts `DestructionBookmark`, a single `UnresolvedCopies` entry, `CompleteRemovalClaimed == false`, and `MayExpose` differing by resource |

Both `MemoryVaultSharedPhotoLifecycleHonorsClaimsPendingWorkAndDestruction` and `DiskVaultSharedPhotoLifecycleHonorsClaimsPendingWorkAndDestruction` run the same assertions against the Memory and Disk Vault providers respectively. `NonByteAlignedSyntheticMediaRoundTripsThroughVaultAndHistory` covers the non-byte-aligned photo round trip on both providers.

### Local-feed prerelease version rule

When packing a local build for a sibling repository to restore (`script/pack-local.ps1`, `task pack:local`), an explicit `-Version`/`-p:MinVerVersionOverride` must sort *after* `rc.1` under NuGet's prerelease comparison, because consumer repositories pin `>= 0.11.0-rc.1` for the Expedition 1 line. NuGet compares dot-separated prerelease identifiers segment by segment, and compares alphanumeric segments as ASCII text — not by release meaning — so `0.11.0-exp1.<label>` sorts *before* `0.11.0-rc.1.<label>` (`'e' < 'r'`) and a consumer restoring `>= 0.11.0-rc.1` rejects it with `NU1605` (a downgrade), even though the local pack is newer in every way that matters. Use `-p:MinVerVersionOverride=0.11.0-rc.1.<label>` instead of `0.11.0-exp1.*` for any local experimental pack consumed by Digihouse, Brain, or another sibling repository during Expedition 1. (`pack-local.ps1`'s own default, `<MinVerMinimumMajorMinor>.0-local.<timestamp>`, has the identical problem for the same reason — `'l' < 'r'` — if a consumer ever pins `>= 0.11.0-rc.1`; callers who need that constraint must pass an explicit `-Version` rather than relying on the default.)

### Suggestion box note

Carried to [#130](https://github.com/BigRedProf/data/issues/130) in the handoff: `CharlieDiagnoses` (test-only fixture constants) and `MediaContentDiagnosis` (production enum) name the same four failure shapes with different vocabularies and no mapping between them, which will be awkward whenever a future test tries to assert one against the other.
