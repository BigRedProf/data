# Chronicle v1

Design draft for [#116](https://github.com/BigRedProf/data/issues/116). Read [Fundamentals](fundamentals.md) first. This proposal defines behavior. See [Story v1](story-v1.md) for the proposed Scribe and Storyteller contracts. Details of the transaction encoding and Library organization remain open.

**A Chronicle is a Story of Stories and their associated media resources. A single authoritative writer establishes a common chronology across all constituent Stories by recording atomic transactions.**

The Chronicle Story is the immutable record of those transactions. Each append preserves every earlier transaction and its position. Copies of a Chronicle can differ in how much history and media they hold.

## Who can write?

**A Chronicle has one authoritative writer at a time.** It may be idle with no active writer. Many people can contribute observations. One authority decides which transactions enter the history and in what order. Ordering and atomicity apply within one Chronicle. An application may use consensus to choose the order of submissions from several Stories or Chronicles. The resulting Chronicle has one authoritative order. Its source histories retain their own orders.

Alice and Bob can chronicle the same football game. Bob sends observations to Alice. Alice commits a single transaction recording a touchdown, six points and a reference to a recorded video. A reader sees all of that transaction or waits. The video transfer itself can happen earlier.

A follower writes copied bits to its own replica. That permission conveys no authority to originate transactions. The [Log](durable-log-v1.md) fences stale writers on one replica. A safe handoff across replicas also requires excluding the former authority and establishing the full authoritative tail. Connectivity loss alone never grants authority. If continuity cannot be established, keep the copy read-only or explicitly start a distinct history from a safe boundary.

## One transaction, several Stories

Each committed transaction is one atomic scribble in the authoritative Story. The writer validates against the history it has seen and conditionally appends at that boundary. Reconcile an uncertain result before retrying. Application rules determine whether the touchdown counts.

A transaction contains an ordered sequence of one or more entries. Each names a constituent Story and carries the Code for one scribble. In the proposed model an entry has two fields, `TextTrail StoryId` and `Code Scribble`. The writer can address the same Story more than once.

Suppose Alice commits transaction 147. The last column shows what participants understand after unpacking each Code.

| Entry | Constituent Story | Meaning |
| --- | --- | --- |
| 0 | Play-by-play | Touchdown pass completed |
| 1 | Scoring | Six points awarded |
| 2 | Commentary | First observation |
| 3 | Commentary | Second observation |
| 4 | Media resource history | Video resource created from a verified recording |

To tell a constituent Story, select its entries in transaction order and preserve their order within each transaction. Both observations enter the Commentary Story together. Its contents are authoritative even if no one stores a separate copy in Love Library.

An application can also write every business event to a single Story and derive other Stories later. A projector might derive a Story of freshman touchdowns by applying eligibility rules to the play-by-play. Rebuilding that Story requires both the history and those rules.

A bookmark through transaction 147 defines a consistent point across every constituent Story, including one whose last entry was in transaction 120. Independent projections can lag. A projection may report progress through 147 only after processing all relevant effects through that transaction.

For a SQL projection, use one database transaction to check the previously processed bookmark, apply the effects of one or more complete Chronicle transactions and persist the new bookmark. For example, condition the progress update on the expected prior bookmark and roll back all projection changes if it affects no row. This prevents two workers from committing the same batch. Resume from the committed projection bookmark after a crash. A Storyteller can have delivered more than the database has committed.

## Reading an entry

Participants agree on the schema for their scribbles. The Chronicle requires no schema declaration per constituent Story. Alice uses the agreed PackRat to produce a Code. The transaction packs that Code with [CodePackRat](../src/Core/Internal/PackRats/CodePackRat.cs), which writes the bit length followed by exactly those bits. An application can still choose the Datum schema when it wants explicit schema identifiers inside its payloads.

Charlie knows the transaction format, the designated media resource history Story and its schema. He resolves each Story identifier and uses the Code length to skip unrelated payloads. He can therefore verify media obligations without a football PackRat. If he cannot resolve a token or interpret a required media decision, he can continue copying bits but cannot certify preservation through that transaction.

## The Genesis Transaction

Every Chronicle has two automatic constituent Stories. The protocol reserves both TextTrail identifiers and defines their schemas. Only one token is universal.

| Story | Token | Purpose |
| --- | --- | --- |
| `StoryDefinitions` | One fixed 8-bit Code | Record each new Story's full TextTrail and Code token |
| `MediaResourceHistory` | Chosen for this Chronicle | Record the lifecycle decisions that determine which media Charlie must preserve |

The Chronicler and every reader begin with just the `StoryDefinitions` binding. A definition packs the new Story's TextTrail directly. The reader can therefore decode a definition before it knows the new token.

When Alice creates a Chronicle, the Chronicler automatically commits its first transaction, the **Genesis Transaction**. Every entry goes to `StoryDefinitions`. The first defines the token for `MediaResourceHistory`, even if Alice never records media. Alice can include initial application Story definitions after it or add them in later transactions.

Genesis uses the ordinary transaction encoding and commit rules. Creation succeeds only once the entire transaction commits. A follower that receives a partial Genesis Transaction waits for the rest before installing any new bindings. A reader rejects a complete first transaction that omits the required definition or contains conflicting bindings.

## Story identifiers and tokens

Alice declares pairs of a `TextTrail` and a short `Code` through the Chronicler. She can declare several before the first application transaction and add more as new Stories appear. Each Chronicle has its own mapping. A token identifies a Story within that Chronicle. It says nothing about the schema of the scribbles.

Keep `StoryId` typed as `TextTrail` and use the tokenizer identifier on its field. This sketch uses proposed Chronicle names and the existing Data packing convention.

```csharp
[PackField(1, ChronicleTokenizerId.Story)]
public TextTrail StoryId { get; set; } = default!;

[PackField(2, CoreSchema.Code)]
public Code Scribble { get; set; } = default!;
```

[RegisterTokenizer](../src/Core/PiedPiper.cs) registers a [tokenized PackRat](../src/Core/PackRats/TokenizedModelPackRat.cs) under the same identifier. It packs the token using CodePackRat. The second field independently packs the scribble Code. Keep each Chronicle's table isolated even when one process opens several Chronicles.

- Use `TextTrail` value equality for token lookups. Compare ordered segments using ordinal string equality. The Core fix is tracked in [#125](https://github.com/BigRedProf/data/issues/125).
- The Chronicler checks every StoryId when adding an entry. Throw for an unknown trail before appending any of the transaction. Never allocate a token implicitly on a lookup miss.
- Keep definitions one-to-one and permanent. Reject conflicts in either direction. Use `DefineToken` and never reassign an existing binding.
- Make definitions recoverable from the history before first use. A definition must be readable without resolving the very token it introduces. A reader starting at a bookmark can rebuild the mapping by replay or load a verified snapshot for that boundary. Never depend on the author's live tokenizer or on later history.

Test recovery starting with only the universal binding. Replay Genesis with and without initial application definitions, then replay a later addition. Test a copy interrupted inside Genesis and a complete transaction missing the required first definition. Resolve a fresh instance of each trail. Verify that a second Chronicle can use the same token for a different trail, and that an unknown StoryId leaves the committed position unchanged.

## Media lifecycle

The writer records lifecycle decisions in the designated media resource history Story. The [Vault](vault-v1.md) design describes one way to store the referenced Codes. A resource has an identity distinct from the Multihash of its content. Several resources can use the same Code.

| Decision | Effect |
| --- | --- |
| Plan | Identify an intended recording and any known content identifier. |
| Record | After successful deposit and verification, associate the resource with the Code. |
| Create | Commit the resource for use, potentially alongside other business events. |
| Delete | Remove it from ordinary use while retaining its recoverable content. |
| Destroy | End the resource's retention claim and record the applicable removal obligation. |

**Preservation begins when Record commits and continues until Destroy.** Plan alone creates no obligation to copy the Code. Charlie must preserve a recorded upload even if Alice has yet to create the application item. Delete leaves that obligation intact. An abandoned recording needs an explicit Destroy decision before its claim can be released. Other resources may still require the same Code.

For example, back up a verified home movie after Record and before Create. Restore it in isolation and verify that Alice can finish creating the item without uploading the movie again.

A deposit can succeed before its recording transaction commits. An inventory scan alone cannot distinguish an orphan from an in-flight deposit. Coordinate cleanup with the writer and pending work. Check every remaining claim before removing a shared Code. Prefer separate Vaults for incompatible retention policies.

The destruction event remains in the immutable history. It authorizes cleanup and cannot prove that every copy has been cleaned. Report known outstanding removals. Coordinating acknowledgments across offline copies is v2 work. Keep content that must later disappear out of the immutable transaction payload.

## What Charlie can promise

Charlie can copy arbitrary bit ranges. To claim preservation through bookmark B, he also needs a Chronicle-aware reader or a trusted result from one. That reader understands transaction framing and media obligations without having to calculate a football score.

1. Identify the Chronicle and establish B at a complete transaction boundary in its authoritative history.
2. Verify the destination prefix through B against the source or trusted evidence. A durable tail beyond B may end mid-scribble.
3. Replay lifecycle decisions through B or use a validated projection. Reconcile later destruction decisions that still govern restoration. Record how current that information is.
4. Verify each required Code by content and exact bit length. Report missing or damaged Codes separately from outstanding removals. Flag stale or unknown destruction information explicitly. The application or operator decides whether to proceed under uncertainty. Known destruction decisions still apply.
5. Check that the decoding rules remain available. Apply the application's independent-copy policy and rehearse recovery in isolation before claiming recoverability.

A bookmark locates history. A preservation report says what was verified, where and through which boundary. Restore must recheck applicable removals before exposing data. A complete copy through transaction 400 may no longer reproduce a video available at transaction 200.

## Preservation and managed archives

An application can manage its own backups. Given a Chronicle and a destination, it should be able to copy or follow history, resume interrupted transfers, monitor progress, verify required media and restore in isolation without registering with a central catalog.

For Digihouse v1, [managed backup](https://github.com/BigRedProf/data/issues/126) adds an inventory. Give each managed copy a stable identity distinct from the Chronicle identity. Record its location, role, verified coverage, integrity checks and restore rehearsals. Keep operational records outside the application Chronicle.

Preservation and destruction reconciliation advance independently. An archive may preserve history through bookmark B while applying later destruction decisions through bookmark D. For example, a copy through transaction 400 can honor a destruction at 500 without importing later application state. Keep evidence of the decision. A missing Code alone cannot tell Charlie whether it was lost or intentionally removed.

V1 applies known decisions and reports uncertainty. [V2](https://github.com/BigRedProf/data/issues/127) coordinates reconciliation across managed copies, including per-copy acknowledgments through D and reporting on offline copies.

## A disconnected author

Alice queues 13 messages with three attachments on a plane. Her laptop owns an ordinary Outbox Chronicle. Weeks later, a follower stops halfway through a transaction. It resumes from the verified bit prefix. The Storyteller retains decoder state or restarts from the last complete boundary. It emits the transaction once complete.

After recovery the application should find 13 requests and verify all three attachments. A phone that writes independently has its own Chronicle. Combining requests, deduplicating sends and resolving uncertain delivery outcomes belong to the mail application. A recovered request is no proof of delivery.

## Decisions still open

- Which 8-bit value will identify `StoryDefinitions`, what are the exact segments of the two reserved TextTrails, and how will v1 encode definition entries?
- Which application policy decides when to issue Destroy for an abandoned recording?
- How will a bookmark bind history, interpretation and any required decoder context?

Exercise these decisions in the [recovery rehearsal](https://github.com/BigRedProf/data/issues/120). No Library layout or distributed election mechanism is assumed.
