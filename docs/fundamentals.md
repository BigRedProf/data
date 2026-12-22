# Meaning in fixed and growing sequences of bits

Design draft for [#115](https://github.com/BigRedProf/data/issues/115). This extends the [accepted Datum ontology](ontology-draft-datum.md). BitRay and the Story model below are proposed vocabulary. They imply no package rename or change to stored data.

Alice writes a single bit, `1`. Bob reads it as true. They agreed on the Boolean schema yesterday. That agreement is enough to make the bit a datum today.

**The agreement that gives bits meaning can travel separately from the bits.** The same principle holds when Alice keeps writing.

| | Fixed | Growing |
| --- | --- | --- |
| Bits alone | Code | BitRay |
| Bits under an agreed interpretation | Datum | Story |

A **bit** has one of two states. A **Code** is a finite sequence of bits, possibly empty. A **schema** gives Codes meaning. A **datum** is a Code together with its schema. A schema identifier names the agreement. A reader still needs access to the agreement to use it.

A **BitRay** starts at a fixed origin and grows by appending bits. Each finite prefix is a Code. A [durable Log](durable-log-v1.md) can store a BitRay.

A **Story** is a BitRay interpreted under an agreement that tells readers how to recognize successive data. A **scribble** is one occurrence of a datum in that sequence. Two identical observations at different positions count as two scribbles.

## What Alice actually writes

Suppose Alice records 1,000 Boolean observations. Each row gives her a different agreement with Bob.

| Agreement | What each scribble carries | What Bob already knows |
| --- | --- | --- |
| BooleanPackRat | One bit | Each bit answers a Boolean question |
| CodePackRat | A length and the Code | How to separate Codes. Reading their contents as Booleans takes a further agreement |
| DatumPackRat | A schema identifier, Code length and Code | How to read the outer representation and resolve the identifier |

The first Story takes 1,000 payload bits. It contains 1,000 Boolean data even if neither participant constructs a .NET `Datum`. The second preserves the boundaries of arbitrary Codes. The third lets Alice vary the inner schema. Even there, Bob knows the outer schema in advance.

The schema can come from a field, a Story definition, a prior agreement or an explicit identifier. A runtime type alone need not identify the encoding. A typed scribe would need an agreed encoding as well as a type.

## Where does a scribble end?

Knowing how to interpret one complete Code may tell Bob too little to read a sequence. Suppose both `0` and `00` are valid Codes. The bits `00` could represent one occurrence or two. The Story agreement must resolve that ambiguity and let Bob recognize complete scribbles without waiting for the Story to end.

A fixed width, a self-delimiting encoding or explicit framing can supply boundaries. An empty Code is legitimate. Repeating it leaves the bits unchanged, so a Story must record occurrence information somewhere, for example with a tag per event. In a Story whose bits alone carry the sequence, every complete scribble must advance the bit position.

## Two readers of one history

Suppose the first two scribbles occupy 3 and 6 bits. Offsets count bits from zero and mark the next bit to read.

| Bits copied | Charlie can resume at | Bob can tell | Bob can restart decoding at |
| --- | --- | --- | --- |
| 5 | 5 | First scribble | 3 |
| 9 | 9 | Both scribbles | 9 |

At offset 5 Bob can retain the two pending bits and wait, or reread from 3. Charlie can resume copying at 5 once that prefix is durable and verified. No network packet, disk block or replication append needs to coincide with a scribble. Invalid encodings require an error. An incomplete tail can still become valid.

A bit offset identifies a position within a particular history. Starting interpretation there also requires a known boundary and any decoder context. Seeking by scribble number may require scanning or a rebuildable index.

## What must survive?

Charlie can preserve a BitRay without learning its schema. Future readers need the interpretation too. Preserve the schema and its version or an enduring way to recover them. Repeating a schema identifier in every scribble cannot by itself keep that knowledge alive.

A [Chronicle](chronicle-v1.md) adds one more obligation. Its Story can identify media whose bits must also survive.
