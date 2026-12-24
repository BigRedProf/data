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
