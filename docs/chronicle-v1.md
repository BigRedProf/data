# Chronicle v1

Design draft for [#116](https://github.com/BigRedProf/data/issues/116). Read [Fundamentals](fundamentals.md) first. This proposal defines behavior. See [Story v1](story-v1.md) for the proposed Scribe and Storyteller contracts. Details of the transaction encoding and Library organization remain open.

**A Chronicle is a collection of Stories and media resources under a single authoritative chronology and lifecycle.**

In football, a single play can change the play-by-play, the score and the status of a video. The Chronicle records those changes together. A scoreboard can read just the Scoring Story. An archivist can preserve the game without knowing how to calculate the score.

```mermaid
flowchart TD
    C[Chronicle] --> T[Chronicle Story]
    C --> S[Constituent Stories]
    C --> M[Media resources]
    S --> G[Play-by-play]
    S --> P[Scoring]
    S --> D[Story definitions]
    S --> H[Media resource history]
```

The **Chronicle Story** is the immutable sequence of transactions that establishes the common chronology. Each **constituent Story** consists of the scribbles addressed to it, in order. The diagram shows logical membership. One copy of the Chronicle Story supplies all those sequences. Media bytes can live in a Vault while their retention decisions live in the Chronicle.

## Who decides and who writes?

**Single authorship is a Chronicle invariant. Single decision-making is an application design choice.**

| Participant | Responsibility |
| --- | --- |
| Dana the Decider | Evaluate business rules against application state and propose a transaction. |
| Alice the Chronicler | Validate Chronicle rules, order publications and commit transactions. |
| Bob the Reader | Tell Stories and build application projections. |
| Charlie the Archivist | Copy, verify and recover history and required media. |

**A Chronicle establishes the order of decisions. The application establishes their business validity.**

```mermaid
flowchart TD
    U[User Dana] -->|Draft and optional bookmark| A[Alice]
    P[Purchase Dana] -->|Draft and optional bookmark| A
    R[Room Dana] -->|Draft and optional bookmark| A
    A -->|Writer ID and expected bit offset| L[Durable Log]
    L -->|Committed history| B[Bob]
    L -->|Committed bits| C[Charlie]
```

Digihouse can start with one Dana processing Posterity commands sequentially. Later, several Danas can submit independent Drafts concurrently to the same Alice. Each business invariant needs a clear owner or a coordination rule. For example, registration, renaming and restoring a user can all claim the same username, even if they write to different Stories.

A single User Dana can publish unconditionally when she controls every way to claim a name. She catches up on startup, checks availability, awaits publication and applies the committed change before checking the next request. Two requests for Russell then produce one registration. An unrelated room change can safely intervene. If her state update fails, she rebuilds or catches up before deciding again.

A replacement server must recover those decisions before resuming. Changing Alice's writer ID fences the old team's writes through the old writer. Forwarding an old Dana's unchecked decisions to the new Alice would bypass that protection.

**A Chronicle has one authoritative writer at a time.** It may be idle with no active writer. Many people can contribute observations. One authority decides which transactions enter the history and in what order. Ordering and atomicity apply within one Chronicle. An application may use consensus to choose the order of submissions from several Stories or Chronicles. The resulting Chronicle has one authoritative order. Its source histories retain their own orders.

Alice and Bob can chronicle the same football game. Bob sends observations to Alice. Alice commits a single transaction recording a touchdown, six points and a reference to a recorded video. A reader sees all of that transaction or waits. The video transfer itself can happen earlier.

A follower writes copied bits to its own replica. That permission conveys no authority to originate transactions. The [Log](durable-log-v1.md) fences stale writers on one replica. A safe handoff across replicas also requires excluding the former authority and establishing the full authoritative tail. Connectivity loss alone never grants authority. If continuity cannot be established, keep the copy read-only or explicitly start a distinct history from a safe boundary.

## From Draft to transaction

A **Draft** is a mutable, ordered collection of StoryEntries. Creating one reserves no position and takes no lock. Abandoning it changes no history. Publication records one immutable **transaction**. A media recording already committed separately retains its own lifecycle even if Dana abandons the Draft.

The following C# sketches illustrate the proposed API. An application can subclass `Chronicle` and `ChronicleDraft` to bind names, TextTrails and schema identifiers once. For example, `FootballChronicle.CreateDraft()` returns a `FootballDraft` with typed properties.

```csharp
FootballDraft draft = football.CreateDraft();
draft.Game.Scribble(touchdown);
draft.Scoring.Scribble(sixPoints);
draft.Crowd.Scribble(cheering);
ChronicleBookmark committed = await draft.PublishAsync();
```

A named property can be as small as the following binding inside `FootballDraft`.

```csharp
public DraftScribe<ScoringEvent> Scoring =>
    GetDraftScribe<ScoringEvent>(StoryIds.Scoring, SchemaIds.Scoring);
```

The concrete `DraftScribe<T>` exposes synchronous `void Scribble(T model)`. It packs the model immediately using the agreed schema and adds the resulting Code and StoryId to the Draft's shared sequence. Later mutations to the model cannot change the entry. A packing failure adds nothing. Publication uses the captured bits directly. No independent Story position or durability promise exists at staging time.

Each Draft has one caller at a time. Freeze its entries on submission. Separate Drafts may be prepared and submitted concurrently. The framework serializes publication internally. An application needs no separate ChronicleWriter object or dedicated OS thread.

## Publishing a decision

```csharp
public Task<ChronicleBookmark> PublishAsync();
public Task<ChronicleBookmark> PublishAsync(ChronicleBookmark expectedBookmark);
```

Both overloads return the bookmark immediately after **this transaction** once durable. Bob can wait for a projection to reach that bookmark before displaying the result. Another publication might already have committed by the time Dana resumes.

| Call | What Dana authorizes |
| --- | --- |
| `PublishAsync()` | Alice may place the transaction next when its turn arrives. |
| `PublishAsync(B)` | Publish only if B still identifies the exact authoritative tail immediately before this transaction. |

Use the second form when an intervening transaction could invalidate the decision. Give Dana a state object that carries its own bookmark. In this Digihouse example the application helper returns a stable view of usernames after processing whole Chronicle transactions through that bookmark.

```csharp
UserSnapshot users = await registry.ReadSnapshotAsync();
users.RequireAvailable(name);

PosterityDraft draft = posterity.CreateDraft();
draft.Users.Scribble(new UserRegistered(name));
ChronicleBookmark committed = await draft.PublishAsync(users.Bookmark);
```

If Dana checked names through transaction 100, she must supply the bookmark for 100. Reading the current tail when creating the Draft could silently authorize a decision against 101. Even an unrelated transaction invalidates the old condition. On a known mismatch, append nothing. Refresh the state and reconsider the command before trying again.

A `ChronicleBookmark` identifies a complete transaction boundary in a particular Chronicle history. Reject a bookmark from another history even at an equal offset. Dana never computes a bit count. The application can supply the snapshot by replaying transactions or reading a projection whose state and progress were committed together.

### What Alice guarantees

1. Take one submission at a time. Alice assigns an order to overlapping calls. Draft creation order conveys no priority.
2. Check any expected bookmark, Story bindings and media transitions against committed history. Reject invalid submissions without advancing the Chronicle.
3. Pack one transaction and conditionally append it through the Story Scribe at Alice's accounted-for end offset. Even for unconditional publication the authorized Log writer supplies its writer ID and the Log checks both authority and offset. The Story layer never handles writer IDs.
4. Await durability before processing the next publication. Advance committed state and return the transaction's bookmark. Alice, Bob and Charlie see only durable history. No reader can observe a pending touchdown.

V1 uses one atomic Log append per transaction. If the Log rejects Alice's authority or continuity, stop and reestablish both before proceeding. A timeout or lost acknowledgment can leave the outcome unknown. Pause dependent publication, recover a stable committed prefix and reconcile the request against it. A durable transaction can survive the loss of its reply. Use an application request identifier where replay must distinguish identical requests. Blind resubmission can duplicate effects.

**Append boundaries are not part of the identity of a Log's contents.** A provider may preserve them. Replicas can copy different ranges and recover the same transactions from the same bits.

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

## Reading a constituent Story

V1 can supply a virtual `IStoryteller<T>` by scanning complete Chronicle transactions and selecting matching entries. Resolve Story tokens as the scan proceeds. Skip unrelated payloads by length. A partial transaction on a follower exposes none of its entries, including entries already present in full. The Storyteller follows the ordinary forward-only [Story contract](story-v1.md).

```csharp
await using IStoryteller<ScoringEvent> scoring =
    await football.GetStorytellerAsync<ScoringEvent>(
        StoryIds.Scoring, SchemaIds.Scoring);

while (await scoring.HasScribbleForMeAsync())
    scoreboard.Apply(await scoring.TellAsync());
```

A **materialized Story** stores the same constituent sequence independently. A **derived Story** applies application rules to produce a new sequence. Materializing Scoring copies scoring scribbles. Calculating the current score requires football rules.

Three seven-bit scoring scribbles advance the Scoring Storyteller's `BitOffset` to 21. Count only delivered payload bits. Exclude the transaction structure, StoryId tokens and Code length prefixes. Reject a zero-bit constituent scribble under Story v1's progress rule. An empty Code packed as a model still has a nonempty encoding.

`GetBookmarkAsync()` on that Storyteller covers the logical Scoring prefix through bit 21. Use a stable logical identity for that constituent history and the Log checksum rules over its exact bits. A virtual implementation may have to replay to compute it. A separate physical copy with its own Log ID needs explicit bookmark translation.

If transactions 148–150 contain only commentary, Scoring stays at 21. A transaction projection can still advance its Chronicle bookmark through 150. A constituent cursor alone cannot prove that progress. Even within transaction 147 Bob can pause between the two Commentary entries. Checkpoint the whole transaction only after both effects have been processed.

## Encoding a transaction

Pack each transaction directly into the Chronicle Story under its agreed schema. Its structure delimits one complete transaction, for example by encoding an entry count and then that many entries. No outer Code length prefix is needed. Individual entries can have different application schemas, so the transaction format carries each payload length once.

Participants agree on the schema for their scribbles. Each constituent Story's `StoryDefinitions` record carries that schema identifier, recorded once when the Story is defined and never changed afterward (see [Story identifiers and tokens](#story-identifiers-and-tokens)). Dana’s DraftScribe uses the agreed PackRat to produce a Code. The transaction packs that Code with [CodePackRat](../src/Core/Internal/PackRats/CodePackRat.cs), which writes the bit length followed by exactly those bits. Constituent scribbles themselves carry no schema overhead; only the one-time definition does. An application can still choose the Datum schema when it wants explicit schema identifiers inside its payloads.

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

Alice declares pairs of a `TextTrail` and a short `Code` through the Chronicler. She can declare several before the first application transaction and add more as new Stories appear. Each Chronicle has its own mapping. A token identifies a Story within that Chronicle.

A constituent Story's definition also carries a mandatory schema identifier (a `Guid`), recorded once and packed unconditionally right after the TextTrail and token — no presence bit, since every definition has one. The schema is immutable: a later definition of the same Story with a different schema identifier is rejected exactly as any other redefinition is. `GetStorytellerAsync<T>` and `DraftScribe` reject a schema that disagrees with the one recorded for that Story, with a distinct mismatch outcome (`ChronicleSchemaMismatchException` in the current implementation). If a Storyteller opens before its Story is defined, the check happens when that definition replays through it, not at open time. Copying, verification and archival never resolve this schema, so they keep working without any application PackRat.

This rule is specific to Chronicle constituent Stories. [Standalone Stories](story-v1.md) keep their existing external-agreement model and record no schema identifier of their own, and the Chronicle itself requires no application-level schema either — only its constituent Stories do.

Genesis records the schema for both reserved Stories too: `StoryDefinitions` itself and `MediaResourceHistory` each carry their own protocol schema identifier (`ChronicleConstants.StoryDefinitionSchemaId` and `MediaResourceRecordSchemaId`), so the rule has no exception even at the protocol layer.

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
- Keep definitions one-to-one and permanent. Reject conflicts in either direction, including a redefinition that only changes the schema identifier. Use `DefineToken` and never reassign an existing binding.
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

## Future batching and other extensions

The first implementation can use one Dana and one transaction per durable append. Keep independent submission possible. Distributed Dana leases, exclusive decision windows, indexing and application snapshots can be evaluated separately.

The following **future optimization** lets Alice drain eligible unconditional submissions that accumulated during a previous flush. The queue contains completed Drafts. A conditional submission can end the batch and be evaluated independently in order. Alice must still validate entries and lifecycle decisions in order and preserve each transaction boundary.

```mermaid
sequenceDiagram
    participant D as Danas
    participant Q as Publication queue
    participant A as Alice
    participant L as Durable Log
    participant S as Disk
    D->>Q: Submit 1
    Q->>A: Draft 1
    A->>L: Append transaction 1
    L->>S: Write and fsync
    D->>Q: Submit 2, 3 and 4
    S-->>L: Success
    L-->>A: Durable
    A-->>D: Bookmark for 1
    Q->>A: Drafts 2, 3 and 4
    A->>L: One atomic append of transactions 2 through 4
    L->>S: Write and fsync
    S-->>L: Success
    L-->>A: Durable
    A-->>D: Each caller gets its own transaction bookmark
```

This would require a way to submit several encoded transactions together. Story v1 exposes single-scribble writes. Provider-internal group commit across several appends can have different recovery semantics from one atomic append. Neither optimization changes the bits Bob reads or authorizes early acknowledgment.

## Acceptance scenarios

Use deterministic fault injection at the append, flush and acknowledgment boundaries. Preserve the initial prefix and record the observable outcome for each caller.

| Scenario | Expected observation |
| --- | --- |
| Interleave Game, Crowd and Game, then mutate the original models | Replay returns the captured values in original order. Abandoning an equivalent Draft adds nothing. |
| Submit two valid registrations conditional on the same bookmark for the same name | Exactly one commits under healthy storage. Dana refreshes after the conflict and rejects the duplicate. |
| Submit independent unconditional Drafts concurrently | Replay yields whole transactions in Alice's order. Each returned bookmark ends its own transaction. |
| Block the first flush with a second Draft waiting | Neither reader sees pending history. Alice issues no second append until the first succeeds. |
| Replace the writer ID without advancing the tail, then separately test a stale offset with valid authority | Each stale append fails independently without changing any bits. |
| Crash before durability or lose the reply after durability | Recover only whole transactions. Reconcile whether the first request survived. The acknowledged durable prefix survives and a lost reply causes no automatic duplicate. |
| Resume inside the second entry of a transaction | Charlie resumes copying at the verified bit. Bob emits nothing from the transaction until complete. |
| Compare virtual and materialized Scoring after unrelated entries | Values, logical offsets and prefix bits match. Only Chronicle progress advances. |
| Restore a recorded video before Create, then test missing, damaged and later destroyed copies | A verified recording can be used after restore. Report loss, corruption and known removal obligations distinctly. |
| Attempt promotion after losing contact with the author | Stay read-only until exclusion, complete authoritative history and required media are established. |

## Decisions still open

- How should a virtual constituent Story derive its stable Log ID and map bookmarks across independent materializations?

- Which 8-bit value will identify `StoryDefinitions`, what are the exact segments of the two reserved TextTrails, and how will v1 encode definition entries?
- Which application policy decides when to issue Destroy for an abandoned recording?
- How will a bookmark bind history, interpretation and any required decoder context?

Exercise these decisions in the [recovery rehearsal](https://github.com/BigRedProf/data/issues/120). No Library layout or distributed election mechanism is assumed.
