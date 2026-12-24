# Library v1

**A Chronicle answers “what history?” A Library answers “where can I open a copy?”**

A Library houses Logs and Vaults. It resolves local references, opens authorized handles and lets callers discover the resources available to them. It can run in memory, on a disk or behind a service. The endpoint can change without changing the history. A human-readable Library name is optional.

This is the first implementation target for [#119](https://github.com/BigRedProf/data/issues/119). The catalog representation and package split are provisional. Test them in [Expedition](expedition-v1.md) before freezing a public contract.

## Finding Posterity

An application service might start with these settings.

```json
{
  "PosterityChronicle": "digihouse/posterity/live",
  "PosterityLibrary": "https://memorial/libraries/love-library"
}
```

The service selects Love and resolves the configured local default for that Chronicle. It can instead specify a copy ID. Fail clearly on an ambiguous selection, even if one copy looks newer. Opening for reading never acquires authorship. Keep backing storage credentials, writer tokens and private endpoints on the server. Give the browser only authorized application operations and projections.

```mermaid
flowchart TD
    A[Posterity service] --> C[Chronicle binding]
    C --> L[Love Library]
    W[Standalone weather Story] --> L
    L --> P[Posterity Log]
    L --> V[Media Vault]
    L --> T[Weather Log]
```

Changing the physical disk or moving content behind a Vault handle is a Library concern. Deciding which media must survive is a [Chronicle concern](chronicle-v1.md). A different application can use these same physical primitives without adopting event sourcing.

## One history, several copies

All four rows below refer to `digihouse/posterity/live`. Transaction numbers make the example readable. Use verified boundaries in actual bookmarks.

| Location | Copy ID | What the operator knows |
| --- | --- | --- |
| Love | A | Production is authoritative through transaction 1,000. |
| Omaha | B | The follower has transactions 1–998 and part of 999. Required media have been verified through 990. |
| External drive | C | An offline archive was verified through 900 last week. Its present health is unknown. |
| Love | D | A preserved snapshot ends at 800. It has its own local binding. |

A snapshot retains its Chronicle identity. An independently managed copy receives a distinct stable copy ID, even in the same Library. Track a relocation of the same copy without changing its identity. A clone managed alongside its source gets a new copy ID. Tags, labels and dates can help find it. None grants authority.

Replicas of one [Log](durable-log-v1.md) retain its definition and Log ID and agree on overlapping bits. Their Library handles, physical locations and writer grants are distinct. A stress test that can diverge gets a distinct Chronicle identity and a new Log ID. A restored prefix with an uncertain authoritative tail cannot silently continue the old history.

## The card catalog

Keep two small kinds of information separate in the first implementation.

1. **Physical inventory.** Within a Library, a stable local reference resolves to one resource kind, Log or Vault, and its provider binding. List, resolve by reference and open by kind. Reject duplicate registrations, wrong kinds and stale bindings. Hide provider settings from discovery. A standalone Vault or Log needs no other registration.
2. **Application bindings.** A Chronicle-aware resolver maps a Chronicle identity and copy ID to its Chronicle Log and media Vault references. Qualify each reference with its Library so storage can span locations. For standalone Stories, bind a Log to an agreed schema and decoder context. A bare Log cannot reveal either its schema or its role in a Chronicle.

Start with explicit configuration or a small persistent manifest for these bindings. A deployment can supply it without a catalog service. Discovery lists only registered, accessible entries. Report an incomplete listing or unreachable resource explicitly. Never invent a registration from a directory name or treat an outage as an empty catalog.

For example, a copy binding for A can resolve `love:history-a` and `media:photos-a`. Preserve the binding, Log definition and required interpretation information alongside the backup. Restore into new locations by mapping local references explicitly. Verify identity, prefix, token definitions and required Vault content before accepting the restored copy. A missing binding must fail without silently creating empty storage.

A card catalog Story is one possible future persistence mechanism. If used, give its Log a bootstrap location independent of the catalog and protect its history. V1 needs neither a universal record schema nor a Vault membership Log.

## Authority and lifetimes

- The Library owns provider configuration and resolves handles. The caller releases handles it acquires. Follow [Story ownership](story-v1.md) for borrowed services. Closing a handle or unregistering an entry does not destroy backing content.
- A checkout policy may broker an existing grant. The Log enforces the replica's writer token and expected offset. Two independent Libraries cannot elect a global author from local facts. V1 uses an explicit operational handoff. Exclude the former authority, prove continuity and verify required media before resuming. An isolated follower stays read-only.
- Alice serializes Chronicle publications. Dana owns business decisions. Prefer a dedicated [Vault](vault-v1.md) per Chronicle copy. Sharing physical content across independently governed histories requires coordinated retention across every claimant. Isolate them until that exists.
- The Chronicle reader resolves its Log and Vault independently. Missing media can leave history readable while preservation fails. A usable Log alone cannot prove a healthy Chronicle.

## Charlie's inventory

A Library answers what is accessible here. Archival remembers managed copies across Libraries, including those currently offline. Keep the [#126 inventory](https://github.com/BigRedProf/data/issues/126) outside the application Chronicle. Record Chronicle and copy IDs, locations, role, availability, last verified preservation boundary B, destruction decisions reconciled through D, verification result and time, and the last isolated restore result and time. Distinguish unverified, unavailable and damaged. Inventory grants no write authority.

Charlie can copy a standalone Vault by enumeration or preserve a Chronicle by replaying its media decisions. For the latter, B and D can advance independently. If a photo disappears during copy, consult authoritative destruction evidence. If one claim remains, the bits are still required. If the final claim ended, honor that decision even when restoring B. Report unresolved evidence and pending removals. Reconcile transfers already in flight before certifying removal. Keep this coordination above the Vault.

## Adoption and packaging

A domain Library houses resources. A NuGet package distributes software. These implementation boundaries can be internal until the experience warrants separate packages.

| Capability | Smallest useful adoption |
| --- | --- |
| Core | Pack and unpack values. |
| Storage | Append bits or deposit immutable Codes without knowing any application schema. |
| Libraries | Resolve Logs and Vaults across providers without importing Chronicles. |
| Stories | Supply a Log and schema directly. No Library required. |
| Chronicles | Supply Log and Vault handles directly or resolve them through an optional binding. Copy, follow, verify and restore one history without managed inventory. |
| Archival | Manage several copies using those same operations. |

Keep dependencies pointing toward Core. Put Chronicle-aware discovery above physical Libraries. Prefer a slim reusable Archival component for iteration one so Brain can exercise it too. Keep Digihouse-specific scheduling, credentials and policy in Digihouse. Extracting everything from Digihouse later would simplify the initial package graph but hide assumptions until the second consumer arrives.

## First acceptance checks

- Register the example copies. Open A by default and D explicitly. Remove the default and reject ambiguous opens. Resolve a standalone Story and Vault without Chronicle code.
- Resume B at its verified bit prefix. Replay only whole transactions. Neither its greater length nor a local checkout promotes it.
- Disconnect C. Keep its historical evidence, report offline and grant no authority. Remap its storage in an isolated restore and verify before use.
- Supply a wrong Log, missing Vault and stale binding separately. Detect each and prevent a false preservation claim. Exercise shared photos and interrupted cleanup in the [rehearsals](expedition-rehearsals.md).
