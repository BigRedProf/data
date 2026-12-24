# A second opinion on Expedition

An independent review of the `expedition` branch at `7a6cdc8`, by Claude, December 24, 2026. The
prototypes are on `expedition-claude`. Nothing here changes a published API or an existing store.

**The architecture is right. Keep the layers and the vocabulary.** Two mechanisms beneath them
get slower with every event recorded, and the branch now has a working replacement for each. Two
other things I would change are matters of philosophy, and those are Russell's and Quinn's call.

## What I love

- **"The agreement that gives bits meaning can travel separately from the bits."** Everything good
  in the design follows from that sentence. Charlie can copy a history he cannot read.
- **Append boundaries are not part of a history's identity.** Most logs get this wrong and let the
  way something was written leak into what it is. It is why a follower can stop mid-scribble.
- **One transaction, several Stories.** A touchdown changes the score and the play-by-play
  together or not at all. The old Stories work could not say this.
- **Publishing against a bookmark.** Dana says what she knew when she decided. That is optimistic
  concurrency explained well enough that nobody needs the term.
- **The Vault's five operations.** I would not add a sixth.
- **The rehearsals.** Most projects discover their recovery story during the disaster.

## What I like, with a nudge

- **Genesis.** One universal token and everything else defined in the history is lovely. Callers
  should not have to choose tokens by hand, though. Core already has `AllocateNextToken`.
- **Libraries.** "Where can I open a copy?" is the right question. The answer is a hand-written
  JSON parser inside a library whose whole purpose is packing data. Store the catalog as a
  [`.datum` file](standalone-datum-file.md).
- **Honest errors.** Separate outcomes for "rejected" and "unknown" are excellent. One is too
  gloomy: if the bookmark cannot be computed after a commit, the caller hears "unknown" about a
  transaction the Chronicle knows is safe.

## What the measurements say

Run `bash labs/run.sh publish read tail` to repeat these. The raw results are in
[baseline.txt](../labs/ExpeditionLab/baseline.txt) and
[prototype.txt](../labs/ExpeditionLab/prototype.txt). Each event carries 200 bytes. They come from
one Windows machine, so trust the shape of the growth more than the exact figures.

| Experiment | `expedition` | `expedition-claude` |
| --- | ---: | ---: |
| Publish one event after 81 KB of history, in memory | 22 ms | 0.16 ms |
| Publish one event after 5 MB of history, in memory | not reached | 0.08 ms |
| Read back one Story of 400 events (81 KB) | 4,670 ms | 87 ms |
| Append 200 bytes to a 4 MB open segment on disk | 1,110 ms | 10 ms |
| Longest wait for a room event while an 8 MB video is recorded | 1,218 ms | 0.4 ms |
| New writer opens as the old one commits | never publishes | publishes |
| One flipped bit in the Log's manifest | can erase history silently | always detected |

## Prototype 1. Fold the history instead of rereading it

A bookmark is a checksum of every bit before it, and every publication returns one. Publishing
event 1,000 therefore hashes events 1 through 999 again. A reader does the same at each
transaction, so doubling a history makes reading it four times slower.

The prototype cuts the history into 8 KB leaves, hashes each one, then hashes the hashes in pairs
until one remains. This is a Merkle tree, arranged the way
[RFC 9162](https://www.rfc-editor.org/rfc/rfc9162) arranges its append-only logs. The promise in
[durable-log-v1](durable-log-v1.md) still holds: **a bookmark depends only on the exact bits before
it**, never on how they were appended, segmented or copied. Taking one no longer means looking back.

It also gives Charlie abilities he lacks today.

- **Find the damage.** Two copies that disagree can locate the first differing 8 KB by comparing
  one hash per level of the tree.
- **Prove growth.** A copy can show that its history begins with yours by sending a few hashes, at
  most about 30 for a terabyte. You need only your old root to check it.

Segment digests, their parent chain and the segment capacity in `LogDefinition` then have no job
left that the tree does not do. I kept them so the comparison would be fair. I would delete them.

**Limits.** The tree lives in memory at about 64 bytes per 8 KB, and each newly opened Log rereads
its history once to rebuild it. Growth proofs cover full leaves and are not yet used by the
copier. `VerifyAsync` still reads every bit on purpose, because remembered hashes cannot see a
disk that decayed yesterday.

### The exact rules (integrity version 2)

`H` is SHA-256. `U(n)` is an eight-byte big-endian count. `P` packs bits as in durable-log-v1.
Each tag is one byte. A leaf is 65,536 bits.

| Value | Input to `H` |
| --- | --- |
| Leaf | `10` ‖ `P(65,536 bits)` |
| Pair | `11` ‖ left ‖ right |
| Root of no leaves | `12` |
| Bookmark at bit n | `13` ‖ `U(n)` ‖ root of the full leaves ‖ `P(bits left over)` |

The root of several leaves splits at the largest power of two smaller than their count. The test
vectors come from a separate Python implementation. Version 1 and its vectors still work.

## Prototype 2. Never write a committed byte twice

The disk Log rewrites its whole open segment on every append. The proposal discusses 1 GiB
segments, so one chat message could rewrite a gigabyte.

The manifest is already replaced atomically at each commit. The prototype lets it carry the
unfinished 4 KB block. Finished blocks go to the segment file once and are never touched again. A
small append becomes one small durable write. The manifest also gained a checksum. Without one, a
single flipped bit reopened a Log at length zero with no complaint.

Tests compare it with an in-memory model across five segment sizes, reopening repeatedly over
debris like that of a writer killed mid-append. Real power loss remains untested, as it was before.

## Prototype 3. Let a Story name its agreement

[Story v1](story-v1.md) opens with "a Story is a Log with an agreement about how to read its bits."
But a Story's definition records its name and token and leaves the agreement out. Someone who
finds the archive in 2076 learns that a Story called Scoring exists and not what it is written in.

The prototype adds an optional schema identifier to each definition, at a cost of 16 bytes and one
bit per Story. Opening Scoring with the wrong PackRat now fails by name. I would make it required.
**This is the one change that cannot be added later**, because the histories written without it
will never contain it.

An identifier is still only a name. The full answer is to deposit the schema's own definition in
the Vault and point to it, so the archive carries its own Rosetta Stone.

## Two bugs worth taking now

Both are small and independent of everything above.

- **Handoff.** `Chronicle.OpenWriterAsync` replays the history and then acquires the grant. If the
  old writer commits in between, the new one holds a stale offset and every publication fails until
  it is reopened. It now catches up after acquiring.
- **Recording.** The Chronicle read the whole video back while holding everyone's place in line.
  It now does so before taking a turn.

## What is not for me

**Five media verbs in the kernel.** By the documents' own table, only Record and Destroy change
what Charlie must preserve. Plan, Create and Delete tell a story about the application, and we
have a wonderful place for those: Stories. I would keep two verbs in the Chronicle, perhaps Claim
and Release. Media handling is about 3,700 lines today, nearly as much as Libraries and more than
the Vault.

**A chronology that knows neither when nor who.** Order is recorded. Time and authorship are not,
so every application will invent its own envelope, as Digihouse did. I would not put an envelope in
the transaction. I would reserve a third Story where Alice may write one line per transaction:
when, on whose behalf, and the request identifier that makes a retry safe. It needs no change to
the transaction format, and nobody who dislikes it has to use it.

**Destroy, as promised to a drive in a drawer.** V2 plans acknowledgments from every copy. An
offline copy may never answer. Consider encrypting each recording under its own key and making
Destroy forget the key. Every copy that lacks the key goes dark at once, wherever it is. The cost
is real: keys need their own careful backup, and identical photos would no longer share storage by
default. It turns the job of chasing videos into the job of guarding a few bytes.

**Everything is internal.** Storage is about 25,000 lines with no public types, and both consumer
trials had to reach in through `InternalsVisibleTo`. We learn what an API is like only by using it
from outside. Publish a small, plainly experimental surface soon.

## What I would like to write

As a consumer, I want to name a Story once and never again handle its token, writer or schema.

```csharp
static readonly StoryKey<ScoringEvent> Scoring = new("Football/Scoring", SchemaIds.Scoring);

await using Chronicle game = await library.OpenAsync("huskers/2026/iowa");

await game.PublishAsync(draft =>
{
    draft[Scoring].Scribble(sixPoints);
    draft[Crowd].Scribble(cheering);
});

await foreach (ScoringEvent play in game.TellAsync(Scoring))
    scoreboard.Apply(play);
```

This is a sketch and has not been built. It needs no new storage concepts.

## What I would do next

1. Take the two bug fixes into `expedition`.
2. Decide on the schema identifier, since it is the one that cannot wait.
3. Adopt the tree and the write-once tail, then delete segment digests.
4. Commit waiting Drafts together. A publication costs one durable write, about 10 ms here, so a
   Chronicle tops out near 100 a second however many Danas are waiting.
5. Index entries by Story. Finding one scribble among 6,400 unrelated transactions took half a
   second because the reader visits them all. The index can always be rebuilt from the history.

## Questions for Russell

1. **Who is the reader in fifty years?** If it is a stranger with only the archive, schemas belong
   in the Vault. If it is always our software, an identifier is enough.
2. **Is time part of history, or only order?** I lean toward time, kept in a Story of its own.
3. **Is Destroy a promise or a request?** The answer decides whether encryption is worth its cost.
