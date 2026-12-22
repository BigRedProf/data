# From bits to Stories

Design draft for [#115](https://github.com/BigRedProf/data/issues/115). This extends the [accepted Datum ontology](ontology-draft-datum.md).

Alice writes a single bit, `1`. Bob reads it as true. They agreed on the Boolean schema yesterday. That agreement is enough to make the bit a datum today.

**The agreement that gives bits meaning can travel separately from the bits.** The same principle holds when Alice keeps writing.

A **bit** has one of two states. A **Code** is a finite sequence of bits, possibly empty. A **schema** gives Codes meaning. A **datum** is a Code together with its schema. A schema identifier names the agreement. A reader still needs access to the agreement to use it.

A **Story** is an append-only sequence of data. A **scribble** is one occurrence of a datum in a Story. If Alice records true five times, Bob reads five scribbles. Appending a sixth leaves the first five unchanged.

A Story can live entirely in memory. When Alice needs to recover it after a restart, she chooses storage that provides that guarantee.

## What Alice actually writes

Suppose Alice records 1,000 Boolean observations. In the proposed API, Alice supplies a schema identifier when she obtains an `IScribe<T>`. Bob does the same when he obtains an `IStoryteller<T>`. The identifier selects the PackRat that packs or unpacks each scribble. Alice and Bob can agree on any of these three representations.

| Agreement | What each scribble carries | What Bob already knows |
| --- | --- | --- |
| BooleanPackRat | One bit | Each bit answers a Boolean question |
| CodePackRat | A length and the Code | How to separate Codes. Reading their contents as Booleans takes a further agreement |
| DatumPackRat | A schema identifier, Code length and Code | How to read the outer representation and resolve the identifier |

With `BooleanPackRat`, 1,000 scribbles occupy exactly 1,000 bits. Alice and Bob already know the schema and the width of each observation. Neither needs to construct a .NET `Datum` or write a schema identifier or length alongside each bit.

Code and Datum are also ordinary schema choices. With `CodePackRat`, Bob can recover the individual Codes even before he knows what they represent. With `DatumPackRat`, Alice can mix observations of different kinds. Bob still knows the outer schema in advance.

The PackRat must let Bob recognize each complete scribble as the bits arrive. A fixed width works for Booleans. A length can delimit variable-sized Codes and distinguish an empty Code from no scribble at all.

## Two readers of one history

Suppose the first two scribbles occupy 3 and 6 bits. Offsets count bits from zero and mark the next bit to read.

| Bits copied | Charlie can resume at | Bob can tell | Bob can restart decoding at |
| --- | --- | --- | --- |
| 5 | 5 | First scribble | 3 |
| 9 | 9 | Both scribbles | 9 |

At offset 5 Bob can retain the two pending bits and wait, or reread from 3. Charlie can resume copying at 5 once that prefix is durable and verified. No network packet, disk block or replication append needs to coincide with a scribble. Invalid encodings require an error. An incomplete tail can still become valid.

A bit offset identifies a position within a particular history. Starting interpretation there also requires a known boundary and any decoder context. Seeking by scribble number may require scanning or a rebuildable index.

## What must survive?

Charlie can copy the bits of a Story without knowing which PackRat Bob uses. Future readers need the interpretation too. Preserve the schema and its version or an enduring way to recover them. Repeating a schema identifier in every scribble cannot by itself keep that knowledge alive.

A [Chronicle](chronicle-v1.md) adds one more obligation. Its Story can identify media whose bits must also survive.
