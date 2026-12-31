# Durable append-only logs for BigRedProf.Data

**Design proposal · v1 · December 19, 2026**  
**Status** — Draft for architecture review. Start with an internal implementation. Consider a public API or separate NuGet package only if experience shows a use for it independently of Stories and Chronicles.

## The decision

Give Stories a durable sequence of bits. Alice can append a complete change atomically. Bob can read the history, catch up, and wait for more bits using the same reader. A backup can copy that history in chunks of its own choosing. All three can agree on the exact prefix they mean without sharing files, record sizes, or application schemas.

**The central promise** — Once a reader can see the end of an append, or a writer receives success, recovery of that replica must preserve the entire prefix through that point under the declared failure model. A single append is never partially visible at the committed tail.

A reader can still *request* half an append. The agreed schema determines scribble boundaries. Append boundaries are not part of the identity of a Log’s contents. A provider may retain them locally. A replica can stop halfway through a scribble, so Stories must establish the last complete replayable boundary before resuming authoritative work.

### How the layers fit together

| Layer | Decision or guarantee |
| --- | --- |
| [Chronicle](chronicle-v1.md) | Dana supplies a Draft and optionally the Chronicle bookmark of the state she evaluated. Alice serializes publication, checks any condition against the authoritative history and validates Chronicle rules. |
| [Story](story-v1.md) | Alice uses the conditional Scribe overload with her accounted-for end offset even when Dana omitted a bookmark. The Scribe packs one transaction directly. A standalone Story can also use unconditional scribbling. |
| Log | The writer binds the writer ID (called the writer token here). The provider enforces the token, session and expected bit offset. Readers see only committed bits. It needs no transaction schema, token table or media catalog. |

V1 Alice awaits one durable append before issuing the next. A provider can serialize admission and commit together. The outstanding reservations and group commits in §3 describe options for Log callers that pipeline operations. They impose no pending application state on Alice. If the response is lost, stop dependent publication and reconcile against the recovered history before retrying.

### Review map

| If you are reviewing… | Start with |
|---|---|
| The abstraction and its limits | [1. Contract](#contract) and [2. Worked example](#example) |
| Failure behavior and writer handoff | [3. Commit and recovery](#commit) and [4. Writer authority](#authority) |
| Backups and operations | [5. Integrity](#integrity) and [6. Replication and recovery](#replication) |
| A .NET implementation | [7. API](#api) and [8. Provider responsibilities](#provider) |
| Evidence required before release | [9. Conformance](#conformance) and [10. Adoption](#adoption) |
| Choices still open for review | [11. Proposed defaults](#defaults) and [Appendix. Integrity vectors](#vectors) |

The eleven decisions below are the agreed design. **Must** denotes a requirement. API spellings, concrete encodings, and the defaults in §11 are proposals for review. This draft changes no published API or stored format.

<a id="contract"></a>

## 1. Contract

| # | Agreed decision | Consequence |
|---|---|---|
| 1 | Continuous bits | An append is atomic. Its boundaries have no lasting logical meaning. |
| 2 | Logical segments | *(Amended by [data#130](https://github.com/BigRedProf/data/issues/130), Dec 29, 2026 — see [§5](#integrity-v2).)* Segment capacity is disk-provider configuration, not part of a Log's identity: a Log's definition carries no capacity, so replicas on different providers need not agree on one to be the same Log. A disk replica fixes its capacity at creation and persists it immutably in its manifest. Metadata consumes no offsets. |
| 3 | Durability | Recovery yields an ordered prefix of complete appends containing all acknowledged and visible content. |
| 4 | Conditional append | Callers can supply an expected bit offset or omit it. The provider always checks one. |
| 5 | Identity | Valid replicas with the same log ID agree wherever they overlap. A potentially lossy restart of authoritative writing uses a new ID. |
| 6 | Integrity | *(Amended by [data#130](https://github.com/BigRedProf/data/issues/130), Dec 29, 2026 — see [§5](#integrity-v2).)* A bookmark checksum depends only on the exact prefix under the agreed, versioned checksum scheme (integrity v2, a history tree, by default; v1, whole-prefix, stays readable). Segment digests are gone; the disk provider's own per-segment checksums ([data#166](https://github.com/BigRedProf/data/issues/166)/[#168](https://github.com/BigRedProf/data/issues/168)) are a separate, physical-storage concern. |
| 7 | Provider boundary | Shared code defines segmentation, verification, following, and replication. Providers enforce storage guarantees and persist segment metadata. |
| 8 | Single writer | One active writing session per replica. Operations assigns authority across replicas. |
| 9 | Following | Independent readers can wait at the current end, including while no writer exists. |
| 10 | Lifecycle | Create, append, read, destroy. Only full segments seal. Logs have no finalization, rewrite, or truncation operation. |
| 11 | Writer fencing | Every provider append checks an opaque `Code` token. Durable compare-and-swap changes the grant of write authority. |

### Vocabulary and invariants

- **Log** — One immutable definition and a growing bit sequence. The definition includes a unique ID and a versioned integrity scheme, which must be known to all replicas. The log contains no application labels. *(Amended by [data#130](https://github.com/BigRedProf/data/issues/130): segment capacity is no longer part of the definition — see [§5](#integrity-v2).)*
- **Replica** — A stored copy of a prefix beginning at zero, identified operationally by its location and log ID. The provider owns its committed length, current writer token, and local session state. A separate replica GUID is unnecessary for v1.
- **Offset** — The count of preceding bits. Offset zero precedes the first bit. Length `L` means bits in the half-open range `[0, L)` are committed. A bookmark at `L` resumes with bit `L`.
- **Segment** — A disk-provider storage unit, not part of a Log's identity. A zero-based logical range of capacity `S`, fixed by the disk replica at creation and persisted in its manifest. For bit `p`, the segment number is `p / S` using integer division and the position within it is `p % S`. At length `L`, there are `L / S` sealed segments and `L % S` bits in an optional partial segment. An exact multiple creates no empty segment.
- **Bookmark** — A log ID, an exclusive end offset and a checksum of that prefix. Stories can add story identity or editions above this layer. A bookmark asserts content, without promising that another copy exists.

Use checked nonnegative 64-bit arithmetic for lengths, offsets and segment numbers. Validate ranges by subtraction before addition. Individual `Code` lengths are 32-bit and bounded by [Core's Code.MaxLength](https://github.com/BigRedProf/data/blob/main/src/Core/Code.cs), currently 1,000,000,000 bits. Stream larger ranges in chunks. A 1 GiB segment contains 8,589,934,592 bits and cannot fit in one `Code`.

### Scope

The provider knows nothing about scribbles, media, commands, events, schemas or projections. A successful append establishes local durability. A chronicle preservation claim additionally requires independent copies, verified required media and the application's recovery policy. A bookmark alone cannot establish those facts.

<a id="example"></a>

## 2. Worked example

Use an eight-bit segment so that rollover is visible. Read the bit strings in logical order, from left to right. Alice starts at length zero with token T.

| Request | Requested content | Expected offset at provider | End on success |
|---|---|---:|---:|
| A | `101` | 0 | 3 |
| B | `1100101` | 3 | 10 |
| C | `00` | 10 | 12 |

After B commits, segment 0 contains `10111001` and seals. Segment 1 starts with `01`. After C it contains `0100` and remains open. A reader sampling the committed length may see 0, 3, 10 or 12, possibly skipping some values. **It must never see 8 merely because a segment filled.**

Bob copies the final prefix using reads of 5, 5 and 2 bits. His replica may durably stop at 5, 10 or 12. At 12, both replicas must have identical content, identical segment 0 digests and identical prefix checksums. At 5, Bob has a valid log prefix but may lack a complete application record.

If Alice's successor swaps T for U at length 10, an old request for C carrying T and the correct offset 10 must still fail. Changing authority consumes no content bits.

<a id="commit"></a>

## 3. Commit and recovery

### Admission, commitment and observation

A writer orders concurrent calls through one admission point. Preserve submission order for sequential submissions, even when the caller has yet to await the first result. Concurrent overlapping calls take the order assigned there. Each admitted request reserves its range. Distinguish two lengths.

| Length | Who uses it | Meaning |
|---|---|---|
| Reserved tail | Writer and provider queue | End of the ordered sequence including accepted, pending writes |
| Committed length | Readers, followers and recovery | End of an atomic, durable prefix |

1. The writer compares any caller-supplied offset with the reserved tail. Two handlers expecting the same position cannot both reserve nonempty ranges there. A mismatched request reserves nothing.
2. The writer supplies the reserved start and session token to the provider. The provider independently enforces order, session, token and exact start against its serialized state. It may queue calls or commit several at once.
3. The provider makes content and the recoverable commit decision durable before publication or successful completion. An append returns its **own exclusive end**, even if a batch commits further.
4. If a preceding reservation cannot commit, dependent reservations cannot slide backward or create a gap. Stop that pipeline, settle pending operations, then reopen from authoritative state before resuming. A clean rejection before admission does not invalidate earlier work.

A caller-supplied expected offset protects a decision against *any* intervening append. Two unrelated room changes may conflict. The higher layer owns revalidation, business idempotency and any finer concurrency checks.

### Recovery oracle

Within one ordered batch of admitted A, B, C, a crash may leave any complete prefix consistent with evidence. “Empty” means no *new* content after the prior durable prefix.

| Evidence before crash | Permitted recovered suffixes |
|---|---|
| No success or observation | Empty, A, AB, ABC |
| A acknowledged | A, AB, ABC |
| B acknowledged, even if A's response is delayed | AB, ABC |
| A reader saw the end of C, even if every response was lost | ABC |
| B definitively rejected after reservation and A acknowledged | A |

A provider may restrict possible results further, for example to all or none for an atomic group. Recovery must never silently roll back an acknowledged prefix to make damaged storage look healthy. If integrity or durable state cannot be established, report the fault and refuse unsafe writes.

**Failure model.** A durable provider must survive process termination, OS crash, abrupt power loss and interrupted rollover on functioning storage honoring the provider's documented persistence guarantees. Out-of-space and I/O failures during subsequent work must preserve prior commits. Destruction of the device or site requires independent preservation. A memory provider can model the semantics but cannot claim power-loss durability.

### Ambiguous results

Cancellation before admission has no effect. Once admitted, a timeout, disconnection or cancellation can leave the result unknown. Report uncertainty explicitly unless absence or success can be proved. Stop issuing dependent writes on an uncertain session. Reestablish ownership and a stable committed view before reconciling.

For an intended append of 500 bits at 10,000, compare the recovered length and content under the same history. If still at 10,000, retry conditionally once earlier attempts cannot later commit. At or beyond 10,500, compare the exact range. Matching bits confirm the desired content is present. They cannot identify which business request produced it. A mismatch demands reconciliation. A length strictly inside that range is impossible for that isolated append on its original replica, but possible on a differently batched follower or after a competing authority wrote other data.


<a id="authority"></a>

## 4. Writer authority

Three independent checks guard the same append. A caller must hold the live local session, present its current token, and supply the exact expected offset. A token is a value compared by bit length and contents. It confers no authentication. Restrict the administration API to authorized callers.

**Simple use.** A replica can start with `new Code(0)` and keep it. The provider still enforces exclusive session ownership across handles and processes. Closing, crashing or losing a session invalidates its ability to write. Reopening with the same fixed token must never revive an old session.

**Coordinated use.** A trusted coordinator assigns a fresh token for each grant. It can call `ChangeWriterAsync(expected, replacement)` without acquiring the old writer's session. The provider serializes this operation with acquisition, publication and commits. A permanently wedged writer must be recoverable through the provider's documented session revocation or recovery mechanism.

| Event | Required result |
|---|---|
| Current token differs from expected | Reject without changing ownership or length. |
| Two coordinators replace T with different fresh tokens | At most one succeeds. The loser cannot revoke the winner using T. |
| Old append races a successful T → U | Commit it durably before the switch, or exclude it and reject it. A delayed success response may arrive after the switch for work committed earlier. |
| Change succeeds | Persist U, invalidate the old session and require a new acquisition. No old append may commit afterward, even after restart. |
| Crash during change, no response | Recover either side of one legal transition. Recovering U must include every old commit ordered before the switch. |
| Change response lost | Authorized management reads back current authority and committed length. Reconcile with the coordinator before retrying. Never assume a timeout restored T. |

The provider must check at the commit decision or provide equivalent serialization. Checking at enqueue time alone lets stale buffered work escape. Token replacement and prior data commits need one recoverable ordering, even if stored separately.

Never recycle grants in a fencing protocol. With T → U → T, a delayed administrative request expecting T could succeed again. Equality-based compare-and-swap cannot detect that reuse. Token selection, leases, clocks, authorization and failure detection belong above the provider.

**Boundary of protection.** A change on replica B cannot revoke authority on an isolated replica A. The operator must prevent original writes on A before enabling them elsewhere. No automated distributed election or failover is part of v1.

<a id="integrity"></a>

## 5. Integrity

### Two questions with different costs

| Question | Evidence | Cost and limitation |
|---|---|---|
| Do two replicas report the same sealed history? | Compare bookmark checksums at the same offset under the same definition. | One comparison. A remembered checksum (v2's tree) cannot detect later damage to bytes. |
| Do prefixes contain the same bits across different layouts or IDs? | Compare the exact lengths and canonical prefix checksums under the same scheme. | A cold calculation may read the whole prefix. |
| Are the stored bits still healthy? | Scrub by reading content and recalculating digests against trusted evidence. | Reads the inspected content. A fresh hash alone cannot prove original correctness. |

<a id="integrity-v2"></a>

### Two schemes: v1 whole-prefix, v2 history tree (current default)

*(This subsection reflects the [data#130](https://github.com/BigRedProf/data/issues/130) decision, Dec 29, 2026, which amends decisions 2 and 6 above and superseded the single digest-chain scheme this section originally described.)* Two versioned integrity schemes exist, selected per Log by `LogDefinition.IntegrityVersion`. A replica must use the scheme its definition declares; a bookmark from one version must fail as a definition or checksum mismatch against the other, never match by accident.

**v1 — whole-prefix (`LogIntegrityProfile.WholePrefixVersion`).** A bookmark checksum is a single hash over the exact packed bits of `[0, offset)` plus the bit count (the [appendix](#vectors) gives the interoperable encoding). Computing it re-reads and re-hashes the entire prefix every time, so reading one Story back gets roughly four times slower each time its history doubles. Kept readable because nothing real had been written under it when v2 shipped; new Logs do not use it.

**v2 — history tree (`LogIntegrityProfile.HistoryTreeVersion`/`CurrentVersion`, default for new Logs).** The prefix is cut into fixed-size leaves, each leaf hashed, and leaf hashes combined in pairs up to one root as in RFC 9162. A bookmark at offset `n` hashes a tag, `n`, the root over the full leaves before `n`, and the leftover bits after the last full leaf, with domain-separation tags distinguishing leaf, pair, empty-root and bookmark inputs. Each replica keeps its own tree in memory and extends it with only newly committed bits, so a bookmark after an append costs work proportional to the new bits, not the whole history; a newly opened replica still pays one full read to rebuild its tree. `VerifyAsync` never trusts the remembered tree — it always rereads storage, so damage to bits already counted is still caught. Growth proofs and damage-location queries are left out until something needs them.

Segment digests — once stored per sealed logical segment and chained through a cumulative head — are removed: no caller outside bookmarks ever used them, and a bookmark now depends on the tree, never on segmentation. A disk replica still computes its own per-segment checksum ([data#166](https://github.com/BigRedProf/data/issues/166)/[#168](https://github.com/BigRedProf/data/issues/168)), but that is a physical-storage check local to one disk replica, unrelated to the portable bookmark checksum below.

### Bookmarks and audits

A checksum covers exactly `[0, offset)` including the exact bit count. It excludes log ID, segment capacity, physical padding, writer token and all append, segmentation or transfer boundaries. Validate a bookmark against its ID and offset before comparing checksums. Comparing *content* across IDs is a separate explicit operation.

Under v1, a full cold-prefix read is an explicit cost of the whole-prefix scheme; cache verified results or accelerate repeated checks only if results remain identical across implementations. Under v2, a replica's remembered tree keeps a bookmark after an append roughly linear in the new bits rather than the whole prefix. Measure both before relying on any particular bookmark frequency.

For two replicas, pick a common committed offset B and compare bookmark checksums there, or verify an independent bookmark at B. Report both lengths and the verified extent. A shorter matching replica is behind. Locating exactly where two checksums at B first diverge needs a damage-location capability deliberately left out of this change (§5 above); for now, a discrepancy demands a direct comparison against actual content. Never report a metadata comparison as a completed scrub.

<a id="replication"></a>

## 6. Replication and recovery

### Follow without switching modes

Each reader owns an absolute position. Read up to the requested maximum of currently committed bits. At the tail, a nonblocking read returns an empty code. Waiting at that position completes when committed length exceeds it. After waking, read again. The wait must avoid losing a commit between checking the length and registering interest. Polling with cancellation or subscribe-then-recheck can satisfy the contract.

A dormant log has no end signal. Closing the writer leaves followers waiting. A bounded copy stops exactly at its target offset, even if the source grows. Cancellation, destruction and loss of the replica are distinct from an ordinary empty read. A waiter must be interruptible. Slow readers cannot require writer acknowledgments or indefinite retention of private buffers.

### Interrupted copy example

Two scribbles occupy three and six bits. Charlie commits five bits to a follower before interruption. Verify the destination through bit 5 against the source, then copy from 5 using the destination writer and expected offset 5. Bob has delivered only the first scribble. His Story bookmark remains at 3. He keeps the two buffered bits or reopens at 3 with the correct decoder context. Once all nine bits arrive he can tell the second scribble exactly once on that cursor.

Even a verified boundary at 9 proves neither that every acknowledged write arrived nor that the source writer has been excluded. Before promotion, also check [Chronicle recovery obligations](chronicle-v1.md#what-charlie-can-promise), including required media and later destruction decisions.

### Copy, resume or start a new history

| Operation | Identity and procedure |
|---|---|
| Create | Assign a new ID and immutable definition. Start at zero. |
| Replicate | Retain the source definition and ID. Give the destination its own authority state. Accept content only through the trusted replication path. |
| Resume replication | Exclude competing destination writes. Verify definition and destination prefix against a sufficiently long source, then append from the destination length. Stop and investigate disagreement or a shorter source. |
| Initialize from content | Choose a new ID and copy a verified prefix. Capacity may differ. Verify the final checksum before making the result available. |
| Restore authoritative service | Retain identity only if the full authoritative tail is established and the previous authority is excluded. If history may have been lost, initialize a new log from a safe application boundary. |
| Destroy | Explicit authorized removal of a particular replica. Invalidate its handles and wake waiters with a terminal error. The higher layer decides when all copies must be destroyed. |

The shared replicator can issue differently sized appends using the destination's exclusive writer. It must never treat the destination's token as evidence of source authority. A bare prefix is insufficient proof of a complete transaction. A recovery coordinator needs a verified story boundary and, for a chronicle, all required media. Rebuild affected projections from that history or a compatible validated snapshot. Reconcile external effects separately.

Deleting one copy does not order other copies to self-destruct. Destruction must prevent stale handles from writing to a replacement at the same location. An operator may repair a replica by rebuilding it from a trusted source. No public in-place history editor is required.


<a id="api"></a>

## 7. Proposed .NET API

Target the same baseline as [BigRedProf.Data.Core](https://github.com/BigRedProf/data/blob/main/src/Core/BigRedProf.Data.Core.csproj), currently .NET Standard 2.1. The following is a contract sketch. Value types in the table stand for immutable validated values, with constructors and error types omitted. Use `BigRedProf.Data.Core.Code` and `Multihash`. No individual operation needs a segment-sized array.

| Value | Members |
|---|---|
| `LogDefinition` | `Guid LogId`, `int IntegrityVersion` *(amended by [data#130](https://github.com/BigRedProf/data/issues/130): segment capacity removed from the definition — see [§5](#integrity-v2))* |
| `LogBookmark` | `Guid LogId`, `long BitOffset`, `Multihash Checksum` (scheme selected by the definition's `IntegrityVersion`) |
| `WriterState` | `Code WriterToken`, `long CommittedBitLength`, read as one consistent snapshot by authorized management |

### Consumer surface

```csharp
public interface ILog
{
	LogDefinition Definition { get; }
	ILogIntegrity Integrity { get; }

	ValueTask<long> GetCommittedBitLengthAsync(CancellationToken ct = default);
	ValueTask<ILogReader> OpenReaderAsync(long bitOffset, CancellationToken ct = default);
	ValueTask<ILogWriter> OpenWriterAsync(Code writerToken, CancellationToken ct = default);
}

public interface ILogWriter : IAsyncDisposable
{
	ILog Log { get; }

	ValueTask<long> AppendAsync(Code content, CancellationToken ct = default);
	ValueTask<long> AppendAsync(long expectedBitOffset, Code content, CancellationToken ct = default);
}

public interface ILogReader : IAsyncDisposable
{
	long BitOffset { get; }

	ValueTask<Code> ReadAvailableAsync(int maxBitCount, CancellationToken ct = default);
	ValueTask WaitForContentAsync(CancellationToken ct = default);
}

public interface ILogIntegrity
{
	ValueTask<LogBookmark> GetBookmarkAsync(long bitOffset, CancellationToken ct = default);
	ValueTask VerifyAsync(LogBookmark bookmark, CancellationToken ct = default);
}
```

`ILogWriter.Log` returns the exact opening handle. `Story.GetScribe` rejects a writer from any other handle before writing, even if both definitions match. `ILog.Integrity` is bound to that handle’s replica. Use it to bookmark the Storyteller’s delivered position, which can lag its buffered reads. A request for a sealed segment must obtain verified evidence, calculate missing evidence or fail explicitly. Operators can inspect the stored metadata separately. Verification succeeds only on a match. A short replica and a mismatch have different meanings.

Direct Log clients can share a writer. Within a Chronicle, Dana submits Drafts to Alice and only Alice uses the authoritative writer. A higher-level librarian may wrap acquisition as a checkout and control who receives a grant. Its unconditional overload obtains the reserved tail inside the admission operation. The reader has a single cursor owner. Open at any committed position including the end. Reject positions beyond it. Require a positive read maximum. Advance only by bits returned. Do not change position on a failed read or a wait.

### Usage

```csharp
// Direct Log example outside a Chronicle.
await using ILogWriter writer = await log.OpenWriterAsync(grant, ct);

// Use when intervening writes cannot invalidate the decision.
long firstEnd = await writer.AppendAsync(activity, ct);

// evaluatedThrough is the exact point used to make this decision.
long roomEnd = await writer.AppendAsync(evaluatedThrough, roomChange, ct);
```

If the room decision used a state older than `firstEnd`, expect a conflict. Reload and re-evaluate the command. Merely substituting the latest offset defeats the condition.

```csharp
// Resume a validated prefix. ApplyAsync owns any partial story frame.
await log.Integrity.VerifyAsync(bookmark, ct);
await using ILogReader reader = await log.OpenReaderAsync(bookmark.BitOffset, ct);
while (true)
{
	Code bits = await reader.ReadAvailableAsync(64 * 1024 * 8, ct);
	if (bits.Length == 0)
	{
		await reader.WaitForContentAsync(ct);
		continue;
	}

	await ApplyAsync(bits, ct);
}
```

Persist the follower's resume point only after its corresponding state, including any necessary framing state, is recoverable. Otherwise resume from the last complete replayable boundary.

<a id="provider"></a>

## 8. Provider responsibilities

### Storage contract

One provider instance represents a storage location. A replica handle is bound to one stored incarnation. Administrative handles stay behind an authorization boundary. Creation must fail on collision. Normal open recovers or rejects unsafe state before returning a handle.

```csharp
public interface ILogProvider
{
	ValueTask<ILogReplica> CreateAsync(LogDefinition definition, Code initialToken, CancellationToken ct);
	ValueTask<ILogReplica> OpenAsync(Guid logId, CancellationToken ct);
}

public interface ILogReplica : IAsyncDisposable
{
	LogDefinition Definition { get; }

	ValueTask<long> GetCommittedBitLengthAsync(CancellationToken ct);
	ValueTask<Code> ReadExactlyAsync(long bitOffset, int bitCount, CancellationToken ct);
	ValueTask<IProviderWriter> AcquireWriterAsync(Code writerToken, CancellationToken ct);
	ValueTask<WriterState> GetWriterStateAsync(CancellationToken ct);
	ValueTask ChangeWriterAsync(Code expectedWriterToken, Code newWriterToken, CancellationToken ct);
	ValueTask DestroyAsync(CancellationToken ct);
}

public interface IProviderWriter : IAsyncDisposable
{
	long InitialBitOffset { get; }

	ValueTask<long> AppendAsync(
		Code expectedWriterToken,
		long expectedBitOffset,
		Code content,
		CancellationToken ct
	);
}
```

- **Acquisition** returns an exclusive session with a consistent starting length. Scope all writes to that session, across multiple provider objects and processes. A released or revoked handle cannot issue further commits.
- **Exact reads** either return the whole requested committed range or fail. Never manufacture zeros for missing data. Shared code can sample length, cap a read, and safely read that immutable prefix. Notification support is an optional optimization.
- **Administration** requires separate authority for grant replacement and destruction. A caller knowing the token has no inherent right to administer the replica. The high-level library assigns fresh IDs or explicitly invokes replication, preventing accidental reuse in ordinary creation.

| Shared framework | Provider |
|---|---|
| Conditional and unconditional consumer overloads, ordered reservations | Independent offset, token and exclusive session enforcement at commit |
| Segment arithmetic, digest rules, bookmarks and reconciliation | Durable content, definition, token and derived metadata storage |
| Waiting, bounded copying, verification and scrubbing | Committed reads, recovery, optional notifications |
| Common behavioral tests and fault schedules | Physical implementation and a test adapter exposing its failure points |

### Operational example

On a clean handoff, stop accepting new work, await all outstanding appends, and dispose the writer. If ownership must be taken away instead, invoke the conditional replacement on the replica. After it succeeds, acquire the new session and read its initial offset. Rebuild application state through that committed point before accepting commands. Successful disposal must settle outstanding operations or surface uncertainty. Disposal is never required to make an acknowledged append durable.

### Observable errors

Expose distinct outcomes using typed exceptions or a discriminated result. Preserve the distinction across transport adapters.

| Outcome | Caller action |
|---|---|
| Invalid range, invalid definition or overflow | Correct the request. No mutation. |
| Expected offset mismatch | Re-evaluate the decision. A pending reservation may be ahead of the committed tail. |
| Busy, stale session or token mismatch | Obtain authority before retrying. Never auto-adopt a replacement token. |
| Definite rejection | This request did not commit. Resolve dependent reservations. |
| Unknown outcome | Stop the session and reconcile. Cancellation after admission is insufficient evidence of rejection. |
| Replica behind, metadata pending | Wait, catch up or rebuild missing evidence. |
| Divergence, corrupt storage or inconsistent authority | Stop affected operations and investigate. |
| Destroyed or obsolete handle | Terminate the operation. Never attach implicitly to a replacement. |

### Provider design freedom

A disk provider might batch framed writes and recover a contiguous committed end. A database provider might commit several appends and the authority check in one transaction. Neither must expose physical records. A full disk implementation must account for torn writes, storage reordering, directory changes, durable publication and errors during flush. Appending five bits after a three-bit commit must protect those first three bits even if both share a physical byte or sector.

A memory implementation is useful for exercising the API and the reference model. A durable provider needs separate evidence. Choosing a production provider, file layout, database, buffer sizes and group commit policy remains open.

### Disk format

The disk provider's on-disk encoding is versioned independently of the integrity scheme in §5; bumping it never changes `LogDefinition.IntegrityVersion`. **Disk format 2** replaces disk format 1 with two changes, and a log written under format 1 is refused with a clear error rather than misread, since the manifest carries the format version and that check runs before anything else is trusted.

- **Sealed metadata records.** Each stored metadata record — the definition, the manifest and a segment's digest evidence — now appends a SHA-256 digest of the record bytes that precede it, checked on every read before the record's fields are trusted. Format 1 stored these records unprotected: a single flipped bit could silently reopen a log believing it had committed nothing, which then risked a subsequent write overwriting acknowledged history. Under format 2 that same damage is a `LogCorruptStorageException` on reopen instead.
- **Write-once tail.** Format 1 rewrote an open segment's entire committed content on every append, so the cost of a small append grew with the open segment. Format 2 writes each append's bits once, at their final position, and never rewrites a committed byte afterward. A segment is divided into fixed-size blocks (4 KiB); a block that fills, or that reaches its segment's boundary, becomes *finished* and is written to the segment file. The bits of the still-open, unfinished block are instead carried directly in the manifest, which is replaced atomically on every commit as before. Recovery validates that the carried tail's length exactly accounts for the gap between the manifest's committed length and the finished bits the segment files hold.

Both changes compose: the manifest's tail travels inside the same sealed, checksummed record as the committed length and writer token, so a torn or bit-flipped manifest is caught the same way whether or not a tail is present.

*(Format 5, [data#130](https://github.com/BigRedProf/data/issues/130), Dec 29, 2026.)* `LogDefinition` no longer carries segment capacity (see [§5](#integrity-v2)), so the definition record no longer encodes it; a disk replica instead receives capacity as provider configuration at `CreateAsync` and persists it in the manifest, immutable thereafter, so `Recover` reads it back rather than trusting a caller-supplied value. The `digests/` folder and its per-segment digest records are removed along with it: a leftover `digests/` folder on open is rejected as corrupt storage rather than ignored or silently recreated. A log written under an earlier format is refused on open, as with every prior format bump.

<a id="conformance"></a>

## 9. Provider conformance

A provider author should be able to implement §8 and run a reusable suite without installing Digihouse, constructing a story or knowing how to calculate a segment digest. The test adapter supplies a fresh location, independent handles, reopen, an observer and deterministic fault controls. Shared code supplies fixtures and the oracle.

### The oracle

Keep an independent ordered record of admissions, bit ranges, successful responses, definitive rejections, observed committed lengths, observed bits, authority transitions and session lifetimes. Record witnessed successes outside the process being killed. For concurrent histories, require at least one legal serialization consistent with real-time order, single-session order, compare-and-swap outcomes and all observations.

1. For each ordered pipeline enumerate prefixes ending at complete appends. Exclude rejected requests and histories crossing a failed reservation. Treat a lost response as unknown.
2. Discard candidates shorter than any acknowledged end or witnessed committed extent. Check observed data and exact contents, including non-byte-aligned ends.
3. Incorporate token changes as zero-content transitions. No commit from a revoked session may follow a successful transition. An acknowledged transition must survive.
4. Compare reopened length, exact bits and token against the remaining candidates. Reopen again without intervening writes. Recovery must be stable. Append a sentinel under a fresh session and verify it starts at precisely the recovered end.
5. Model each replica's own admissions separately. Compare replicas by overlapping bits and canonical checksums. Source append boundaries need never be reconstructible from follower storage.

### Required cases

| ID | Exercise | Required evidence |
|---|---|---|
| C01 | Write the same bits in one append, one bit at a time and randomly chunked | Equal content and bookmarks. Matching segment digests for a common definition. |
| C02 | Capacities 1, 7, 8, 9 and 31 bits. Exact fill, rollover and one append spanning several segments | Correct arithmetic and sealing. No visible mid-append tail. |
| C03 | Large offsets beyond 32 bits, a segment larger than `Code.MaxLength`, near-overflow ranges using a synthetic reader | Correct streaming calculations, no integer wrap or segment-sized allocation. |
| C04 | Two simultaneous conditional requests at the same tail, then concurrent unconditional requests | At most one conditional append wins. Accepted ranges are contiguous and ordered. |
| C05 | Pipeline A, B, C. Reject B, lose B's reply or delay A's reply | Apply the §3 oracle. No gap or silent relocation of C. |
| C06 | Kill after publication but before acknowledgment, with a reader witness | Recovery retains every observed bit and length. |
| C07 | Commit 3 bits, attempt 5, interrupt each storage step | The original 3 bits survive. Only lengths 3 and 8 are permissible. |
| C08 | Race acquisition on separate handles and processes, including a shared empty token | Only one local writer. Old handles fail after release or replacement. |
| C09 | Race T → U and T → V, with pending writes and correct offsets | One winner if both valid attempts run to completion without faults. No later T commit. |
| C10 | Crash before, during and after a token change. Drop the success reply | Recovered authority and contents match one legal ordering. Old sessions stay invalid. |
| C11 | Crash after full-segment commit before digest persistence. Inject conflicting metadata separately | Rebuild missing records. Surface conflicts. Preserve committed length. |
| C12 | Remove, truncate, reorder or damage physical data, including a middle range and the active tail | Detect injected discrepancies through recovery checks or scrub against trusted evidence. No zero-fill or silent repair. |
| C13 | Race a commit with entry into wait. Close and reopen writer. Cancel an idle waiter | No missed content or false terminal end. No leaked waits. |
| C14 | Pause a slow reader while another follows. Copy through B while source grows | Writer proceeds. Independent cursors. Bounded copy ends exactly at B. |
| C15 | Restart a differently chunked follower inside a scribble. Change one common bit or shorten the source | Resume a verified prefix. Refuse divergence or insufficient source length. |
| C16 | Initialize a different ID and capacity from identical bits | Same canonical checksum at every tested offset. Identity-sensitive verification rejects the other ID. |
| C17 | Repeated create, destroy with open handles, restore a copy at the old location | No clobber. Waiters terminate. Stale handles cannot access the replacement. |
| C18 | Cancel before admission and after submission. Inject an ambiguous network reply | Definite absence before admission. Later uncertainty cannot masquerade as definite absence. |
| C19 | Empty content, all-zero values of different bit lengths, partial last byte with dirty padding | Apply §11 policy. No padding leaks into comparisons or digests. |
| C20 | Open two replica handles with the same definition. Supply the second writer to a Story over the first | Reject at Scribe creation. Neither tail changes. Each integrity service reads its own replica. |
| C21 | Interrupt the §6 copy at bit 5 and restart after discarding reader buffers | Verify at 5, decode from 3, finish at 9. Reject promotion until authority and continuity are established. |
| C22 | Hold the first Chronicle flush while another Dana submits. Then lose the first reply | No early visibility or second append. Resolve the first outcome before proceeding. A stale Dana bookmark fails even if the Log writer still has authority. |

C20–C22 are integration checks across [storage](https://github.com/BigRedProf/data/issues/121), [Stories](https://github.com/BigRedProf/data/issues/122) and [Chronicles](https://github.com/BigRedProf/data/issues/123). Keep their schema-aware fixtures above the provider suite.

### Fault injection and evidence

**Deterministic storage simulation.** For small fixtures interrupt before and after each write, persist barrier, namespace publication, commit decision, token update, visibility change and response. Model volatile and stable state separately. Lose, reorder or tear writes to the extent permitted by the storage contract. Preserve completed durable barriers. Include a fault on the second recovery attempt and test a full device during rollover. Never classify damage beyond the failure model as an ordinary valid crash outcome.

**Real provider tests.** Run a child writer and independent reader, kill the writer at controlled points, reopen from a fresh process and compare with the oracle. For transactional backends, exercise aborts, disconnections and lost commit replies. For durable qualification, document the backend's persistence assumptions and test storage loss of unflushed data through an appropriate harness. A process kill alone cannot establish power-loss durability.

**Release evidence.** Keep the provider version, platform, storage configuration, seed, ordered operation trace, injected fault, external observations, legal results and actual recovery result for every failure. Require a replayable minimized case for regressions. Run fast deterministic cases in ordinary verification. Publish durable qualification results separately per supported configuration. No provider earns a durable claim from the memory tests.

<a id="adoption"></a>

## 10. Adoption and release gates

### Reuse from Tape

| Existing source | Carry forward | Change |
|---|---|---|
| [TapeSeriesBitStream](https://github.com/BigRedProf/data/blob/main/src/Tape/TapeSeriesBitStream.cs) and [tests](https://github.com/BigRedProf/data/blob/main/tests/Tape.Test/TapeSeriesStreamTests.cs) | Bit ranges, rollover and regression cases | Give readers independent cursors. Commit partial bits without requiring disposal. |
| [TapeHelper](https://github.com/BigRedProf/data/blob/main/src/Tape/Internal/TapeHelper.cs) and [DiskTapeProvider](https://github.com/BigRedProf/data/blob/main/src/Tape/Providers/Disk/DiskTapeProvider.cs) | Aligned copy optimizations and bit packing examples | Replace arbitrary overwrites, short-read padding and separate mutable label updates with recoverable append semantics. |
| [BackupWizard](https://github.com/BigRedProf/data/blob/main/src/Tape/BackupWizard.cs) and [SeriesDigestEngine](https://github.com/BigRedProf/data/blob/main/src/Tape/SeriesDigestEngine.cs) | Integrity concepts and restore fixtures | Chain through each preceding head. Stream exact content independent of playback position. Keep client checkpoints at higher layers. |

[TapeProvider](../src/Tape/TapeProvider.cs) exposes byte-range reads and writes, separate labels, creation, enumeration and lookup. [S3 Tape work #87](https://github.com/BigRedProf/data/issues/87) targets that existing extension point and its optional package. Keep its full and incremental BackupWizard / RestorationWizard round trips as Tape compatibility tests. They do not establish atomic tail publication, stale-writer rejection or [Vault removal of recoverable versions](vault-v1.md#what-successful-destruction-covers). Any future S3 provider for the new contracts needs independent qualification. Neither #87 nor AWS dependencies are prerequisites for the first memory and disk providers.

Build alongside Tape with no runtime dependency on it. Preserve existing consumers and formats. If importing existing series, validate order, gaps, duplicates, content lengths and trusted evidence before copying. Assign a fresh log ID and compare the independently computed prefix checksum. Do not silently reinterpret old labels as the new integrity format.

### Recommended sequence

1. **Contract and executable examples.** Review the choices in §11, publish reference vectors and build a small independent model of bits, reservations and ownership. Walk the §2 example through recovery and handoff.
2. **Reference provider and common suite.** Implement the memory provider, reader, writer, digest services and simulated failures. Exercise at least two independent consumers and a differently batched follower.
3. **One durable provider.** Qualify against §9 on a documented configuration. Measure acknowledgment latency, throughput, restart time, cold bookmark cost, scrub throughput and catch-up while writing. Defer a second engine until the first exposes a concrete need.
4. **Preservation rehearsal.** Copy and audit a representative Digihouse story and a Brain fixture, restore in isolation, verify bookmarks and replay application-safe prefixes. Demonstrate detection of a damaged replica. Verify required media separately before making any chronicle-level preservation claim.

Approval of this design authorizes no migration, automatic failover, new production guarantee or deletion of Tape. Implementation and deployment decisions remain separate.

<a id="defaults"></a>

## 11. Proposed defaults for review

The eleven decisions in §1 do not settle the following details. These defaults make the draft testable.

| Choice | Proposed default | Reason |
|---|---|---|
| Empty append | Reject zero-bit content at the log boundary. Permit empty writer tokens and the empty prefix. | A zero-bit append has no observable position change. Stories must frame even an event with an empty payload. |
| Token replacement | Reject identical expected and replacement values. Close releases only the local session. | A successful change should actually invalidate the previous grant. |
| Unknown outcomes | Fault the affected writer session and require reconciliation or explicit reacquisition. | Avoid silently replaying queued commands under changed assumptions. |
| Replica coverage | Support prefixes starting at zero only. | Suffix-only archives need a trusted starting point and additional verification rules. |
| Capacity | *(Settled by [data#130](https://github.com/BigRedProf/data/issues/130): capacity is disk-provider configuration, not a Log-level default — see [§5](#integrity-v2).)* A disk replica requires an explicit positive value on creation, persisted immutably in its manifest. Test non-byte-aligned capacities. | Keep performance tuning separate from correctness and from Log identity. |
| Integrity profile | *(Settled by [data#130](https://github.com/BigRedProf/data/issues/130).)* The appendix's whole-prefix profile rescans the entire prefix on every bookmark, costing roughly four times longer each time history doubles; the history tree adopted as v2 keeps that cost roughly linear in new bits instead — see [§5](#integrity-v2) and the lab's `read` experiment measurements on [data#170](https://github.com/BigRedProf/data/issues/170). | Exact-prefix checksums are portable, but frequent rescans dominated cost at realistic Story sizes. |
| Package and API | Use the names in §7–8 as review sketches. | Confirm idioms, exception taxonomy, cancellation and serialization before publishing. |

**Bookmark cost.** A Log append returns its exclusive end offset. Alice returns a Chronicle bookmark for that exact transaction boundary. A Log bookmark additionally requires the prefix checksum. Keep the explicit integrity operation and measure its cost. Never substitute an offset alone for verified prefix evidence during recovery. The Chronicle bookmark representation remains open.


<a id="vectors"></a>

## Appendix. Candidate integrity profile and examples

This appendix documents **v1** (`LogIntegrityProfile.WholePrefixVersion`), the whole-prefix encoding below, kept readable per [§5](#integrity-v2) but no longer the default. **v2** (`HistoryTreeVersion`/`CurrentVersion`), the history tree described in §5, is a separate scheme with its own domain-separated leaf, pair, empty-root and bookmark hashes and its own independent test vectors (`HistoryTreeTests`); it is not an extension of the encoding below. Use SHA-256 and expose the resulting digests as SHA-256 `Multihash` values. The inputs below use raw digest bytes without multihash prefixes or text encoding.

- `H` hashes the concatenated byte strings in order. Each leading tag is exactly one byte, shown in hexadecimal.
- `U(n)` is an unsigned eight-byte big-endian encoding of the nonnegative bit count. The API range remains limited to `long.MaxValue`.
- `P(bits)` packs the first logical bit at bit 0 of the first byte, then bit 1, and so on, matching Core's bit indexing. Unused high bits in the last byte are zero. The empty sequence contributes no packed bytes. Repack across chunks and restart bit indexing at the beginning of the specified range.

| Value | Input to SHA-256, in order |
|---|---|
| Baseline | `00` ‖ `U(S)` |
| Content of sealed segment i | `01` ‖ `U(S)` ‖ `P(segment i)` |
| Parent of segment 0 | Use the baseline directly |
| Parent of segment i > 0 | Use the preceding head directly |
| Head of segment i | `02` ‖ `parent[i]` ‖ `content[i]` |
| Bookmark checksum through offset n | `03` ‖ `P(first n bits)` ‖ `U(n)` |

The checksum places the exact length last. A streaming implementation with a copyable hash state can retain the state through the last full byte, then finalize a copy with any partial byte and the length. Keep the partial bits available for the next append. The reference behavior remains a complete read of the requested prefix. No provider must serialize private hash state.

### Golden examples for §2

With capacity 8, the first eight bits pack as `9d`. Prefixes of 10 and 12 bits both pack as `9d 02`. Their checksums must differ. For an additional chain check, extend the original 12 bits by `1111`. Segment 1 then packs as `f2` and must take **head 0** as its parent.

| Value | Expected raw digest in hexadecimal |
|---|---|
| Prefix 0 | `dc4c8669df128318c5790c414c870cc76c585268552851e78d3ee8604dbec0e3` |
| Prefix 3 | `d7ddaa1417b01c662fcfdab2ce7a86a88170fb00aaa0a0b7c6126c4cc1ae418b` |
| Prefix 10 | `e97a396cbde054e6248924392c18433a290d78e6f2523b4b35eb17f9f5a42d20` |
| Prefix 12 | `46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b` |
| Baseline | `4b7735f6f1a0cef18db371351b21e5fb694b89d3bd90731797ce797746c97dfc` |
| Content 0 | `93b3726875bfd1de6779c1b57a1dac4f455ca9d66506578a8898240bf39858da` |
| Head 0 | `6555de02aadedde973462f3fe56c5325c6dcb7ce8ce93bd21718ecc986f73ed2` |
| Content 1 | `9c353213eed432bcde0ae30c24da7c5bf10a63debde94a5b66b6c50aca38f90c` |
| Head 1 | `a96f87c71ed06229b6678754acdfc6beaba216da12ad6c437121948b14036500` |
