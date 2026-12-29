# Story v1

Design proposal for [#117](https://github.com/BigRedProf/data/issues/117), part of [#114](https://github.com/BigRedProf/data/issues/114). Read [From bits to Stories](fundamentals.md) first. The signatures below describe a proposed contract. Shipping APIs, packages and stored formats remain unchanged.

**A Story is a Log with an agreement about how to read its bits as a sequence of data.** Alice scribbles one observation. Bob tells one observation. Charlie can copy the bits between devices without learning the agreement.

## A thousand observations

Alice and Bob each construct a lightweight, concrete `Story` over their local [Log](durable-log-v1.md) and PiedPiper. They independently supply the agreed schema identifier. Alice records 1,000 Booleans in exactly 1,000 logical bits.

```csharp
var story = new Story(log, piedPiper);
await using var writer = await log.OpenWriterAsync(writerToken, ct);
var scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);

foreach (bool observation in observations)
    await scribe.ScribbleAsync(observation, ct);
```

Bob can catch up and then follow with the same forward-only cursor.

```csharp
var story = new Story(localReplica, piedPiper);
await using var teller = await story.GetStorytellerAsync<bool>(
    CoreSchema.Boolean, bitOffset: 0, ct: ct);

while (await teller.HasScribbleForMeAsync(ct))
    Display(await teller.TellAsync(ct));

ShowCaughtUp();

while (true)
    Display(await teller.TellAsync(ct));
```

A new scribble arriving between the two loops remains available. Bob never has to coordinate a subscription with a separate replay request. Replication transports arbitrary committed bit ranges. A device that should see only selected data can follow a separate projection.

## Contract sketch

`Story(ILog log, IPiedPiper piedPiper)` borrows both dependencies. Its factories have the following signatures.

```csharp
public IScribe<T> GetScribe<T>(
    ILogWriter writer, AttributeFriendlyGuid schemaId);

public ValueTask<IStoryteller<T>> GetStorytellerAsync<T>(
    AttributeFriendlyGuid schemaId, long bitOffset = 0,
    CancellationToken ct = default);
```

```csharp
public interface IScribe<T>
{
    ValueTask<long> ScribbleAsync(T model, CancellationToken ct = default);
    ValueTask<long> ScribbleAsync(
        long expectedBitOffset, T model, CancellationToken ct = default);
}

public interface IStoryteller<T> : IAsyncDisposable
{
    long BitOffset { get; }

    ValueTask<bool> HasScribbleForMeAsync(CancellationToken ct = default);
    ValueTask<T> TellAsync(CancellationToken ct = default);
    ValueTask<LogBookmark> GetBookmarkAsync(CancellationToken ct = default);
}
```

Resolve the schema with [IPiedPiper.GetPackRat&lt;T&gt;](../src/Core/IPiedPiper.cs) when opening either handle. Fail if unavailable or incompatible with `T`. Two valid schemas can assign different meanings and boundaries to identical bits. The Story cannot detect every disagreement. Preserve the agreed schema, version and required decoder context alongside the history. A change that breaks interpretation requires an explicit migration or an agreed versioned encoding. A standalone Story keeps this external-agreement model and stores no schema identifier of its own; a [Chronicle constituent Story](chronicle-v1.md#story-identifiers-and-tokens) is the one place that records a mandatory schema identifier in its definition.

### Ownership and Log integration

Alice opens and disposes the authorized writer. The Scribe borrows it. The Log checks writer authority on every append. Neither Story nor Scribe handles writer tokens or needs disposal. Bob disposes each Storyteller, which owns its independent Log reader and any decoding buffers. Keep borrowed services alive throughout use. Callers serialize operations on an individual handle. Independent handles may share services that support concurrent use.

The [Log consumer surface](durable-log-v1.md#api) supplies both bindings for the two-argument Story constructor.

- In `GetScribe`, require `ReferenceEquals(writer.Log, log)` before any write. Two replicas can share a Log ID and have different writing authority.
- For a Log-backed Storyteller, delegate to `log.Integrity.GetBookmarkAsync(BitOffset, ct)` at the delivered position. Read-ahead cannot advance this bookmark. A [virtual constituent Story](chronicle-v1.md#reading-a-constituent-story) instead bookmarks its logical payload prefix. Its bit offset cannot be used against the underlying Chronicle Log.

## Scribbling

Pack one model independently and submit its exact Code in one atomic append. Return the exclusive end bit offset from that append. An unconditional call appends at the Log's admitted tail. A conditional call also requires the supplied expected offset to match atomically. A rejected condition appends nothing. After an uncertain result, reconcile with the Log before retrying.

The Scribe keeps no expected position and performs no history scan. Its caller must establish a suitable starting boundary and agreement. Multiple producers may share a writer where permitted. A [Chronicle](chronicle-v1.md) additionally requires one authoritative writer, validation against known history and a conditional append. One transaction is one outer scribble, even if it contains many constituent entries. There is no batch overload in v1.

### Exact encoding

Concatenate the results of independently packing each model. Story adds no offset, length, schema ID, checksum or inter-scribble padding. The selected PackRat determines all bits within the scribble.

- `BooleanPackRat` consumes one bit. `CodePackRat` supplies its own length. `DatumPackRat` supplies the inner schema ID and Code length.
- Treat each scribble's start as position zero for both packing and unpacking. For example, [MultihashPackRat](../src/Core/Internal/PackRats/MultihashPackRat.cs) aligns its digest. A reader starting at Log bit 3 must align relative to bit 3. Only the exact committed bits are readable, including in a partial byte.
- The decoder must recognize one complete value without waiting for the Log to end. Reject zero-bit scribbles and successful decodes that consume no bits. An empty Code remains a valid value because its length occupies four bits. This rule applies at the Story boundary.
- Distinguish a request for more input from a malformed encoding or I/O failure. A synchronous PackRat can be retried against buffered bits from the same boundary. Isolate tentative decoder state so a retry cannot apply side effects twice. Avoid treating every exception as a short read.

## Telling and resuming

`BitOffset` counts preceding bits. Initially it equals the requested starting position. Only successful delivery by `TellAsync` advances it. Each call delivers one `T`, including legitimate default values such as `false`.

| Next scribble in the observed prefix | HasScribbleForMeAsync | TellAsync |
| --- | --- | --- |
| Complete | True | Deliver and advance |
| No complete scribble yet, including a partial tail | False | Wait for more bits and retry |
| Detectably invalid | Throw | Throw |

Availability checks may perform I/O and cache a decoded value. They never wait for future appends. Repeated checks leave the same value available. A waiting reader must observe bits that arrive between checking and waiting. Cancellation or failure before delivery leaves the public position unchanged. Keep or reconstruct enough state to retry safely.

Suppose A occupies three bits and B occupies six. Charlie copies the first five bits and stops. Bob tells A and checks again.

| Local length | Charlie's verified copy position | Bob's delivered position | Available to Bob |
| ---: | ---: | ---: | --- |
| 5 | 5 | 3 | Nothing complete |
| 9 | 9 | 3 | B, even after repeated checks |
| 9 | 9 | 9 | Nothing complete |

Bob's bookmark at 3 covers exactly the first three bits, even if the reader has fetched nine. After a restart Bob can reread from 3 while Charlie resumes copying from his own verified prefix. A consumer persists progress through the last scribble it has **processed**. Delivery alone cannot establish application progress.

### Bookmarks and seeking

Reuse `LogBookmark(LogId, BitOffset, Checksum)`. `GetBookmarkAsync` covers precisely the prefix before the next undelivered scribble. Computing a checksum may require reading the prefix. Reading `BitOffset` is cheap. Neither requires a scribble count.

Seek by opening a fresh Storyteller at zero or a known boundary within the committed length. Reject negative offsets and offsets past the tail. For a saved bookmark, verify the Log identity and prefix before relying on it. A matching checksum cannot prove a boundary under a particular schema. Restore any required context, such as a Chronicle token table, by replay or a verified snapshot. Seeking by ordinal requires scanning or a rebuildable index outside this contract.

### Recovery

Atomic appends of complete scribbles preserve an initially valid authoritative tail. A replica can atomically append a chunk ending partway through a scribble. A committed replica length alone cannot establish a safe writing position.

For promotion, hold a stable replica prefix, replay from a trusted boundary until caught up and compare the public position to that same prefix length. A shortfall needs reconciliation. Resume replication or recover a verified complete prefix into a distinct history if policy permits. Even equality cannot prove that all acknowledged transactions arrived. Apply the Chronicle's authority, continuity and media recovery rules before resuming writes.

## Compatibility with BigRedProf/stories

The existing interfaces live in [BigRedProf/stories](https://github.com/BigRedProf/stories/tree/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Core). Data supplies the [PackRat](../src/Core/PackRat.cs), [BitStream](../src/Core/BitStream.cs) and [Tape](../src/Tape) facilities. Introduce the proposed API separately. Keep existing readers, protocols and fixtures available during migration.

| Existing use | Transition |
| --- | --- |
| [IScribe](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Core/IScribe.cs) takes an array of Codes | Use the Code schema and scribble each item in order. A loop can commit a prefix. Retain the legacy path where callers require other batch semantics. |
| [IStoryteller](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Core/IStoryteller.cs) returns StoryThing and seeks by record number | Project the payload as `T`. Keep ordinals in an adapter where required. Translate checkpoint N by scanning N complete records and summing their target encoded lengths. |
| [FileStoryLog](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Core/Disk/FileStoryLog.cs) stores framed records | Validate header, record order and checksums with the legacy format. Extract each Thing and encode once with CodePackRat. Reconcile any torn or suspect tail before claiming completion. |
| [API listener and sequencer](https://github.com/BigRedProf/stories/tree/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Core/Internal/ApiClient) recover gaps using record offsets | Keep existing network clients on their protocol. New clients follow a local replica. Transport owns reconnection and bit-level resumption. |
| [Backup and restore](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/StoriesCli/BackupEnginge.cs) concatenate packed Codes | Reuse the verified logical Code stream with its exact bit length. Exclude physical padding and checkpoint metadata. Do not wrap the stream in another Code. Check the final boundary explicitly because the legacy restore loop catches end-of-stream even inside a record. |
| [StoryLogger](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Logging/StoryLogger.cs) writes packed Datums as Codes | Read the outer Code first, then unpack the Datum. Moving to direct Datum or typed LogEntry encoding requires a new stream and explicit conversion. |

Migrate into a separate destination from a stable source. Compare every decoded payload and its order, verify the target prefix and record translated checkpoints before switching readers. Retain the source for rollback. A legacy ordinal, file byte position and Story bit offset are different units.

### Fixture comparison

The [golden samples](https://github.com/BigRedProf/stories/blob/42101bd887f1870d72fc51f1e958214e0ce4528f/src/Golden/golden.txt) record the existing logical lengths. The proposed Code column follows [CodePackRat](../src/Core/Internal/PackRats/CodePackRat.cs) and its [length encoding](../src/Core/Internal/PackRats/EfficientWholeNumber31PackRat.cs). All counts exclude file framing, checksums and storage padding.

| Sample | Payload bits | StoryThing bits | Tape bits | Proposed Code bits |
| --- | ---: | ---: | ---: | ---: |
| story-byte-aligned | 48 | 128 | 64 | 64 |
| story-mid-byte | 3 | 71 | 7 | 7 |
| story-zero-bit | 0 | 68 | 4 | 4 |
| story-back-to-back | 16 | 88 | 24 | 24 |

In this order, legacy next-record positions 0, 1, 2, 3 and 4 map to bit offsets 0, 64, 71, 75 and 99. Concatenate the exact bits. Appending the stored hex bytes with their trailing padding would shift the boundaries.

For the `log-entry` sample, a typed entry occupies 624 bits, its Datum occupies 768, CodePackRat framing of that Datum takes 784 in total and the old StoryThing takes 848. Each transition changes the agreement. For 1,000 Boolean observations, the corresponding calculated sizes are 1,000 bits as Booleans, 5,000 as individually framed Codes, 133,000 as individual Boolean Datums and 69,000 as legacy StoryThings carrying one-bit Codes.

## Implementation acceptance cases

1. Match each golden Code bit for bit, including the empty value. Replay the 99-bit concatenation from every translated checkpoint. Reject accidental double framing.
2. Round-trip 1,000 Booleans in 1,000 bits. Test an alignment-sensitive model starting at every bit position modulo eight against independent packing.
3. Split a variable-width sequence at every bit, including inside a length. Check availability repeatedly, cancel a waiting read, restart at the public bookmark and finish without gaps or duplicates. Exercise append between check and wait.
4. Reject a zero-progress decoder and a known invalid encoding. Simulate an I/O fault separately. Never turn these into an indefinite wait.
5. Reject a mismatched writer, stale writer token and stale expected offset. Confirm that a successful append returns its own end offset even if another producer immediately follows.
6. Confirm that disposing one cursor leaves others usable, and that checking availability cannot change the bookmark. Rebuild token context before resuming a tokenized Story.
