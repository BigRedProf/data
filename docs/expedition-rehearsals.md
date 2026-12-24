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

Verification: `task verify` (Debug) on `expedition` at `fc7f236302686fe10d3da805a586946b19e0c8c2` — build succeeded, 951 tests passed, 0 failed, 0 skipped. Release config and `dotnet pack` were not re-run for this audit pass; no production code changed.

This pass is a row-by-row audit against the test suite already merged through Waves A–C (PRs #136–149). It found existing coverage for Dana & Alice and Shared photographs, and confirmed a genuine gap on Charlie's outbox end-to-end rehearsal, which still needs its own session.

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

### Charlie and the outbox — gap (priority 1, not yet executed)

Only fixture data exists: `tests/Expedition.Fixtures/CharlieOutboxFixtures.cs` builds the 13 requests, 3 attachments (including one non-byte-aligned payload via `FixtureCode`), the 14th request, the strictly-inside-request-13 interrupt offset, and the four `CharlieDiagnoses` names. `CharlieOutboxFixtureTests.cs` only checks the shape of that fixture data (catalog contents, interrupt offset, distinct diagnoses as strings) — it never opens a `Chronicle`, `Library`, or `Vault`, so none of the five steps in this doc have been executed end to end. No test anywhere references `CharlieOutboxFixtures` outside `tests/Expedition.Fixtures`.

The closest existing coverage is generic, not Charlie's data, and does not add up to any step:

- Step 1–2 (interrupt strictly inside a transaction, reopen, resume from the verified bit, replay from the last complete boundary, concurrent append of request 14, bounded copy ending at B): `ChronicleC3Tests.ResumeAfterInterruptedCopyMatchesFullCopyAndTwoPositionsVerifyIndependently` and `ChronicleC3Tests.FollowDoesNotBusySpinOnPartialTransactionTailAndCatchesUpOnceComplete` exercise the same `ChronicleHistoryCopier` resume/replay machinery, but against synthetic `Game` publications with no attachments, no Vault, and no 13/3/14 catalog.
- Step 3 (restore into a clean Library, exactly 13 requests once each, all 3 attachments, zero sends, survives a second restart): no test restores `CharlieOutboxFixtures` into a `Library`. `LibraryAcceptanceTests.OfflineCopyPreservesHistoryReportsUnavailableAndRemapsForIsolatedRestore` restores a single photo into a remapped `Library` copy, which proves the remap/restore mechanics but not the outbox-specific assertions (request count, zero sends, second-restart stability).
- Step 4 (distinct diagnoses for missing/corrupted attachment, unavailable Vault, divergent same-length Log): production `MediaContentDiagnosis` values (`PendingDeposit`, `MissingRequired`, `StaleOrUnknownDestructionEvidence`, `IntentionallyDestroyed`) cover the shared-photo lifecycle but do not correspond to Charlie's four `CharlieDiagnoses` constants (`missing-attachment`, `corrupted-attachment`, `unavailable-vault`, `divergent-same-length-log`); nothing in `src/Storage/` currently emits those four as certification outcomes.
- Step 5 (two copies at different positions, disconnect one, exclude the former writer, a bounded copy missing request 14 cannot take over authorship): the "two positions verify independently" half is covered by the same `ChronicleC3Tests` method above, but the authority/exclusion assertion specific to a follower missing request 14 is untested.
- The disk child-process-kill helper CJ asked for (or an explicit gap note) is also a gap: `tests/Expedition.Fixtures/FaultBarrier.cs` only injects an in-process `FaultBarrierKilledException` at a named boundary (`FaultBarrierMode.Kill`); no test anywhere starts and kills a real child process. Every "Kill" intervention in the current suite is the in-process substitute, not the real check — flagging this explicitly per the instruction not to report a substitute as the real check.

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

### Suggestion box note

Carried to [#130](https://github.com/BigRedProf/data/issues/130) in the handoff: `CharlieDiagnoses` (test-only fixture constants) and `MediaContentDiagnosis` (production enum) name the same four failure shapes with different vocabularies and no mapping between them, which will be awkward whenever a future test tries to assert one against the other.
