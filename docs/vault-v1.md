# Vaults for BigRedProf.Data

**Design proposal · v1 · December 20, 2026**  
**Status** — Agreed design for architecture review. Companion to [Durable append-only logs](durable-log-v1.md). Start with an internal implementation. Consider a public API or separate NuGet package only if experience shows a use for it independently of Stories and Chronicles.

## The decision

**A Vault is a durable, content-addressed collection of immutable Codes.** A Code is a finite sequence of bits. Its multihash identifies it. A Code can be larger than any single instance of the .NET `Code` class.

Alice deposits a home video. Bob can retrieve it as soon as the complete Code is committed. Charlie can discover, copy and verify it years later, even if the application that deposited it is gone.

> A Code is either present in its entirety or absent. No caller can read even the first bit of an unpublished deposit.

The **Log** preserves order. The **Vault** preserves independently retrievable Codes. Each works on its own. A Chronicle combines the two and supplies the meaning of references, ownership and retention. Neither physical provider needs to interpret the other.

Sections 1–5 specify the contract. Section 6 sketches an implementation. Sections 7–8 describe operational use and how to test the promises. API spelling, error types and defaults remain open for implementation review. This document changes no published API or stored format.

## 1. Five provider operations

| Operation | What the caller can rely on |
|---|---|
| `Deposit(source, expected?)` | Publish one complete Code durably and return its multihash. If supplied, the expected multihash must match before publication. |
| `Retrieve(id, destination)` | Transfer exactly the committed bits in order, including the precise final bit, or report failure. |
| `Exists(id)` | Report whether the Code is committed and present. No content scan is required. |
| `Destroy(id)` | Return `true` if this call removed a present Code, `false` if it was already absent. Report errors separately. |
| `Enumerate()` | Yield multihashes incrementally. A successful full pass includes every Code present throughout the pass. |

The concrete `Vault` supplies the in-memory `Code` overloads and independent verification. Providers implement only the five operations above.

### Identity and size

- The multihash is the sole public storage key. A Vault assigns no additional identity. A second deposit of the same bits under the same hashing rules yields the same ID and one logical member. It creates no reference count.
- Count bits with a checked, nonnegative signed 64-bit length. Preserve zero-length Codes, trailing zero bits and partial final bytes. Packing, compression, buffering and storage metadata must leave the logical Code unchanged.
- Use bounded buffers for streaming. The existing [Code.cs](https://github.com/BigRedProf/data/blob/main/src/Core/Code.cs) limit of 1,000,000,000 bits applies to one in-memory value. Keep it unchanged. A larger Code remains retrievable through `BitStream`.
- Two media resources may reference one Code. The Chronicle must account for both before authorizing destruction. Independent lifetimes can also be isolated in separate Vaults.

## 2. Publication, reads and recovery

Each provider declares its failure model, including the failures it survives and the scope of its redundancy. A successful deposit, **or visibility to another caller before the reply arrives**, commits the provider to recovering the complete Code after a covered failure, unless a subsequent destruction removed it.

### Alice deposits X for the first time

Assume X starts absent. Each row describes a fresh observation while the indicated state holds.

| Alice's progress | Exists(X) | Bob's retrieval | Charlie's enumeration |
|---|---|---|---|
| Some bits received | False | Missing, zero bits delivered | X absent |
| All bits received, validation pending | False | Missing, zero bits delivered | X absent |
| Validated, publication pending | False | Missing, zero bits delivered | X absent |
| Durably published, reply pending | True | Complete Code available | X included if present throughout the pass |
| Reply received | True | Complete Code available | Same guarantee |

A provider may write temporary files or parts privately. Only the committed collection is observable. A duplicate deposit leaves the existing committed Code readable throughout staging. Aborting the duplicate must preserve the original.

1. Consume the input and compute its identity over the exact logical bits. Alice may omit the expected ID. Charlie normally supplies it when copying.
2. Reject a mismatch before publishing anything from that attempt, even if the expected ID already exists. An existing name alone cannot validate new input.
3. Publish the complete Code and the information needed to recover its exact length as one atomic change. A successful duplicate can reuse an intact committed copy.
4. Reclaim abandoned staging data without exposing it through any operation or removing an active deposit. Recovery must never promote an incomplete upload.

A crash before publication leaves no new visible Code. A lost response can leave the caller uncertain about publication. If the ID is known, check presence and verify as appropriate. Otherwise retry with identical input when permitted by current retention policy. A timeout alone establishes neither success nor failure.

### Retrieval into a caller's stream

A read can draw bits only from a committed Code. A missing Code fails before any bits are written. Once a read begins, concurrent destruction may allow it to finish or cause an explicit failure. A broken destination or interrupted transfer can leave a prefix in the caller's stream. **The caller must discard failed output.** Atomic publication does not imply rollback of an arbitrary destination.

An application that needs atomic output can retrieve into private storage and publish its result after success. V1 requires no `OpenRead`, range service, seeking, playback support or public segmentation.

## 3. Destruction and concurrency

For a single multihash, publication, membership checks, read admission and destruction each take effect at one point during the call. The order must respect completed calls. Concurrent calls may take effect in either order. Response order alone cannot establish the outcome. Different multihashes can proceed independently. There is no global writer token or multi-Code transaction.

### Charlie destroys X while Alice deposits X

Assume X starts absent, both calls complete normally and no other operation changes X.

| Order of effects | Destroy(X) | Final state |
|---|---|---|
| Charlie checks and finds absence, then Alice publishes | `false` | X present in full |
| Alice publishes, then Charlie removes X | `true` | X absent |

At 99% uploaded, Charlie has nothing to destroy. The same holds at 100% before publication. A `false` result neither cancels Alice's upload nor reserves the ID. With X initially present, two racing destroys and no deposit yield exactly one `true` and one `false`.

The provider must decide presence and removal atomically. A wrapper that calls `Exists` and then independently deletes has a race between the calls. Retrying destruction preserves absence if nobody deposits again, although the Boolean may change. After a lost reply, a retry returning `false` cannot tell Charlie who removed X.

### What successful destruction covers

The Vault removes every copy of that committed Code it maintains for itself, including redundancy and recoverable versions under its control. Recovery must preserve absence until a later deposit. Hiding the current entry while retaining a restorable internal copy is insufficient. Ordinary file removal is the intended baseline. Secure overwriting of physical media is outside the contract.

| Copy or activity | Responsibility |
|---|---|
| Internal mirror, fallback copy or provider-managed recoverable version | This Vault must complete removal before reporting success. |
| Existing reader | May finish or fail. New reads observe absence until another publication. |
| Independently administered backup Vault | Charlie applies destruction separately under Chronicle policy. |
| Earlier export or data already delivered to a caller | The custodian of that copy controls its lifetime. |
| Concurrent deposit, old replication job or restore | Higher layers coordinate these writers to prevent unintended reintroduction. |

If removal cannot complete, report failure. A failed call can require recovery or cleanup. The provider must not mask pending removal of recoverable copies with a normal `false` on retry. It must complete cleanup or continue reporting failure. Internal recovery records are permitted. No permanent public tombstone is required.

## 4. Enumeration

Every provider supports enumeration so Charlie can discover Codes without an application catalog. Even if the Chronicle is lost, Charlie can recover the bits from a surviving Vault. Reconstructing their business meaning may still require the Chronicle.

- A successful pass from the first request through exhaustion includes every ID continuously present for that interval.
- A Code deposited or destroyed during a pass may appear or be missed. Each yielded ID must have been committed and present at some point during the pass.
- Order is unspecified. Duplicates are allowed. Callers can process results incrementally. A failed or abandoned pass establishes no completeness guarantee.

For example, Charlie has passed C when Alice deposits B. That pass may miss B. A later complete pass must include B if it remains present throughout. An ID can also disappear between enumeration and retrieval. Record or reconcile the miss before claiming a complete copy.

## 5. Integrity and Core

`Exists` answers a cheap membership question. `Verify` asks whether the ordinary retrieval path returns bits whose multihash matches the requested ID. A damaged file may still have a directory entry.

The concrete Vault implements verification once. Stream the provider's ordinary retrieval into a bounded hashing destination, finalize after successful completion and compare the resulting multihash with the requested ID. A provider cannot substitute its stored metadata or override the verdict. A successful check covers that retrieval. Other internal replicas may still need separate checks.

### Streaming compatibility

Add `Multihash.FromBitStream` to Core. For every representable Code, the following equality must hold for each supported algorithm and every division of the input into chunks.

```csharp
Multihash.FromBitStream(stream, algorithm) == Multihash.FromCode(code, algorithm)
```

Use [Multihash.cs](https://github.com/BigRedProf/data/blob/main/src/Core/Multihash.cs) as the compatibility reference. It hashes raw bytes for aligned Codes and includes the exact bit length as a 64-bit big-endian value in the existing partial-byte procedure. Stream the same packed content incrementally. Carry partial bytes across buffer boundaries and finalize only once at the logical end. Reuse that implementation for verification and deposit validation.

Before freezing the format, review the identity encoding for unambiguous representation across all supported bit lengths and publish compatibility fixtures. Keep any incompatible format decision explicit and versioned. Never silently reassign existing IDs.

## 6. Proposed .NET shape

Prefer a concrete, sealed `Vault` wrapping an `IVaultProvider`. The synchronous sketch shows responsibility and overloads. Method bodies, asynchronous signatures, cancellation and concrete exception types are deferred.

```csharp
public interface IVaultProvider
{
    Multihash Deposit(BitStream source, Multihash? expected = null);
    void Retrieve(Multihash id, BitStream destination);
    bool Exists(Multihash id);
    bool Destroy(Multihash id);
    IEnumerable<Multihash> Enumerate();
}
```

The public wrapper exposes those operations plus the following members, shown as signatures only.

```csharp
public Vault(IVaultProvider provider);
public Multihash Deposit(Code code, Multihash? expected = null);
public Code Retrieve(Multihash id);
public bool Verify(Multihash id);
```

The wrapper can adapt a small Code to a stream and retrieve into a bounded in-memory destination. An oversized result must fail clearly with guidance to use the streaming overload. The provider owns synchronization and durability because only it controls publication and removal.

### Proposed defaults for implementation review

| Question | Starting point |
|---|---|
| Which algorithm identifies new deposits? | Use Core's SHA-256 profile consistently across v1 Vaults. Reject unsupported profiles explicitly. An expected ID is an assertion about the input. |
| Who owns streams? | The caller. Consume from the current position to logical end and write at the destination's current position. Leave both open. Document how the caller delimits a finite source. |
| How does verification report problems? | Return `true` for a match and `false` for a completed comparison that differs. Report missing content, read failures and provider unavailability distinctly. |
| What if storage is unavailable? | Propagate an error. Neither absence nor a completed enumeration can be inferred. |
| What happens on cancellation? | Before publication, abandon private work if possible. Once the result is uncertain, tell the caller to reconcile. Never acknowledge a partial transfer as complete. |

## 7. Charlie's two backup jobs

**Copy a Vault.** Enumerate the source, retrieve each Code, deposit it with the expected multihash and verify the destination. Use bounded streaming or temporary storage. Include an existing destination Code in the verification plan even if no transfer was needed. For a changing source, report what was checked and what remains unresolved. A single pass cannot certify a snapshot or authorize removal of extra destination Codes.

**Preserve a Chronicle through bookmark B.** Preserve and verify the Log through the complete replay boundary for B. Let the Chronicle determine the required Codes and applicable destruction decisions, including later decisions that still govern restoration. Verify those Codes in the destination. Apply known removals locally and report outstanding or unknown removals elsewhere. Coordinating per-copy acknowledgments is [v2 work](https://github.com/BigRedProf/data/issues/127). Enumeration is unnecessary when the Chronicle supplies the full set.

Suppose a Vault contains a retained photograph A, a completed deposit B whose Chronicle reference never committed, and a destroyed video C awaiting physical cleanup. A physical pass might discover all three. Preservation requires A, can omit B and must enforce the applicable destruction of C. Charlie must coordinate copying with retention policy before moving data.

### From a recording to a preservation report

The [Chronicle media history](chronicle-v1.md#media-lifecycle) identifies each resource separately from the multihash of its Code. The Vault never interprets StoryIds, resource states or Chronicle bookmarks.

| Last committed decision through B | What Charlie must do |
| --- | --- |
| Plan only | No content obligation yet. A completed deposit may still be awaiting Record. |
| Record | Preserve the verified Code even when the application has not created its item. |
| Create or Delete | Continue preserving the Code. Delete changes ordinary application access. |
| Destroy | Release this resource’s claim. Enforce removal where no remaining claim requires the Code. |

For example, record a home movie, then capture B before Create. Copy and verify the movie. Restore in isolation and finish Create without another upload. If a later Destroy through D governs that restore, suppress the destroyed resource even though B predates D. A surviving resource with the same multihash still needs the bits. Track preservation through B and the freshness of destruction information through D separately.

The recording path deposits the Code, verifies it and commits Record. Coordinate pending deposits, Record, and cleanup so removal cannot slip between verification and commit. Recheck remaining claims under that coordination before calling `Destroy`. A provider’s atomic removal cannot answer whether a resource still needs the bits.

To certify a destination, Charlie verifies its content against each required multihash over the exact logical bit length. Check previously present content too. Report absence, mismatch, failed verification attempts and pending removals separately. A successful existence check alone cannot establish preservation.

The Chronicle owns planning, recording, creation, deletion, destruction authorization and shared references. A crash after deposit but before recording the reference can leave an unreferenced Code. Enumeration can find candidates for cleanup. Absence from one catalog scan alone never establishes that an in-flight or shared Code is safe to destroy.

## 8. Conformance and release checks

Run the same behavioral suite against each provider through independent clients. Test Core and the concrete wrapper separately. Use deterministic pauses around publication and removal so both legal orders are exercised without relying on timing.

| ID | Exercise | Required evidence |
|---|---|---|
| V01 | Round-trip lengths 0, 1, 7, 8, 9, 15, 16 and 17 bits, including trailing zeros | Both overloads preserve every bit and exact length. |
| V02 | Compare Core hashing for fixed fixtures, random Codes, single-bit chunks and random splits | Identical `FromCode` and `FromBitStream` results for each input, independent of chunking. |
| V03 | Generate streams beyond `Code.MaxLength` and 32-bit bit counts. Test checked arithmetic near the 64-bit limit separately. | Bounded memory, no wrap, no truncation. Oversized in-memory retrieval fails clearly. |
| V04 | Pause a first deposit mid-transfer and after validation before publication | No ID visible, no readable prefix, destruction reports absence. |
| V05 | Supply a wrong expected ID, including one already present. Interrupt a duplicate deposit. | No unintended publication or damage to existing content. |
| V06 | Race identical deposits and independent deposits | Each successful ID retrieves correctly. Identical inputs share one logical member. |
| V07 | Pause after publication before acknowledgment, observe from another client, then crash | Complete Code and length survive every covered failure, even with the reply lost. |
| V08 | Force both orders of deposit and destruction, then race two destroys | Results and recovered state match §3, including Boolean values. |
| V09 | Destroy during a slow retrieval. Interrupt the destination separately. | Complete correct transfer or explicit failure. No successful short read. New reads respect removal. |
| V10 | Interrupt removal between redundant copies, then retry and reopen twice | No false success while cleanup remains pending. A successful removal stays absent across recovery. A fresh deposit is allowed. |
| V11 | Damage stored data while keeping the entry. Inject missing data and transport errors separately. | Common verification never accepts damaged data. Missing or unavailable storage is distinguishable from a completed mismatch. |
| V12 | Mutate a multi-page listing. Inject duplicate IDs and a page failure. | Continuous members appear on successful passes. Staged Codes never appear. Failure cannot look like exhaustion. |
| V13 | Copy between providers with different layouts, then preserve a Chronicle using only its required IDs | Matching IDs and exact bits across providers. Report missing required Codes and unresolved destruction separately. |
| V14 | Deposit, interrupt before Record, then resume Record while cleanup runs | No premature removal. Once Record commits, the verified Code is required even before Create. |
| V15 | Record two resources sharing X. Delete one, destroy it, then destroy the other | Retain X until the final claim ends. Restore through an earlier B honors later applicable removals. |
| V16 | Restore with one offline backup and a known later Destroy | Apply the known decision locally. Report the offline copy as unresolved. Never claim fleet-wide completion. |

V13–V16 exercise the [Chronicle](https://github.com/BigRedProf/data/issues/123) and [recovery rehearsal](https://github.com/BigRedProf/data/issues/120) above the provider. Use the [managed inventory](https://github.com/BigRedProf/data/issues/126) for the offline-copy case.

Before release, record each provider's failure model and test evidence, review the Core fixtures, and demonstrate recovery after lost replies and interrupted cleanup. The tests above are acceptance criteria for future implementations.
