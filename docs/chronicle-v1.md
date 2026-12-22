# Chronicle v1

Design draft for [#116](https://github.com/BigRedProf/data/issues/116). Read [Fundamentals](fundamentals.md) first. This proposal defines behavior. The transaction encoding, Story APIs and Library organization remain open.

A **Chronicle** is a Story of transactions together with the media resources its history requires. The Chronicle Story records what happened. The [Vault](vault-v1.md) holds Codes that the Story can identify but cannot reproduce. The same Chronicle may have several copies with different coverage.

## Who can write?

**A Chronicle has one authoritative writer at a time.** It may be idle with no active writer. Many people can contribute observations. One authority decides which transactions enter the history and in what order. There is no implied ordering between Chronicles.

Alice and Bob can chronicle the same football game. Bob sends observations to Alice. Alice commits a single transaction recording a touchdown, six points and a reference to a recorded video. A reader sees all of that transaction or waits. The video transfer itself can happen earlier.

A follower writes copied bits to its own replica. That permission conveys no authority to originate transactions. The [Log](durable-log-v1.md) fences stale writers on one replica. A safe handoff across replicas also requires excluding the former authority and establishing the full authoritative tail. Connectivity loss alone never grants authority. If continuity cannot be established, keep the copy read-only or explicitly start a distinct history from a safe boundary.

## One transaction, several Stories

Each committed transaction is one atomic scribble in the authoritative Story. The writer validates against the history it has seen and conditionally appends at that boundary. Reconcile an uncertain result before retrying. Application rules determine whether the touchdown counts.

The scoring and play-by-play Stories can be read by selecting events in transaction order and preserving their order within each transaction. A projector can store either Story in Love Library, update a scoreboard or answer a question directly from replay. A projection that reports progress through a transaction must have processed all its relevant effects. Independent projections can lag by different amounts.

A constituent Story is meaningful even if nobody has materialized it. A projection is disposable only when its inputs and interpretation survive. Replaying the scoring events cannot recreate the video.

## Media lifecycle

The Chronicle records lifecycle decisions. A resource has an identity distinct from the Multihash of its content. Several resources can use the same Code.

| Decision | Effect |
| --- | --- |
| Plan | Identify an intended recording and any known content identifier. |
| Record | After successful deposit and verification, associate the resource with the Code. |
| Create | Commit the resource for use, potentially alongside other business events. |
| Delete | Remove it from ordinary use while retaining its recoverable content. |
| Destroy | End the resource's retention claim and record the applicable removal obligation. |

A deposit can succeed before its recording transaction commits. An inventory scan alone cannot distinguish an orphan from an in-flight deposit. Coordinate cleanup with the writer and pending work. Check every remaining claim before removing a shared Code. Prefer separate Vaults for incompatible retention policies.

The destruction event remains in the immutable history. It authorizes cleanup and cannot prove that every copy has been cleaned. Track outstanding removals, including offline copies. Keep content that must later disappear out of the immutable transaction payload.

## What Charlie can promise

Charlie can copy arbitrary bit ranges. To claim preservation through bookmark B, he also needs a Chronicle-aware reader or a trusted result from one. That reader understands transaction framing and media obligations without having to calculate a football score.

1. Identify the Chronicle and establish B at a complete transaction boundary in its authoritative history.
2. Verify the destination prefix through B against the source or trusted evidence. A durable tail beyond B may end mid-scribble.
3. Replay lifecycle decisions through B or use a validated projection. Reconcile later destruction decisions that still govern restoration. Record how current that information is.
4. Verify each required Code by content and exact bit length. Report missing or damaged Codes separately from outstanding removals. If destruction information is stale or unknown, withhold a current clearance for restore.
5. Check that the decoding rules remain available. Apply the application's independent-copy policy and rehearse recovery in isolation before claiming recoverability.

A bookmark locates history. A preservation report says what was verified, where and through which boundary. Restore must recheck applicable removals before exposing data. A complete copy through transaction 400 may no longer reproduce a video available at transaction 200.

## A disconnected author

Alice queues 13 messages with three attachments on a plane. Her laptop owns an ordinary Outbox Chronicle. Weeks later, a follower stops halfway through a transaction. It resumes from the verified bit prefix. The Storyteller retains decoder state or restarts from the last complete boundary. It emits the transaction once complete.

After recovery the application should find 13 requests and verify all three attachments. A phone that writes independently has its own Chronicle. Combining requests, deduplicating sends and resolving uncertain delivery outcomes belong to the mail application. A recovered request is no proof of delivery.

## Decisions still open

- How will a standard reader find media decisions and skip unfamiliar application payloads?
- Which planned or recorded resources require preservation before creation, and when may abandoned recordings expire?
- How will managed copies obtain current destruction decisions and report completion after reconnecting?
- How will a bookmark bind history, interpretation and any required decoder context?

Exercise these decisions in the [recovery rehearsal](https://github.com/BigRedProf/data/issues/120). No Library layout or distributed election mechanism is assumed.
