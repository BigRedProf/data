# Standalone `.datum` files (draft)

> Parent: [#93](https://github.com/BigRedProf/data/issues/93). This is a provisional
> design note, not a decision — see *Decisions for Russell* below. No production code,
> test fixtures, published signatures, serialized formats, build scripts, or release
> changes accompany this note.

#93 asks for a way to save and load a single packed [`Datum`](../src/Core/Datum.cs) as a
file, so an app can persist something like settings, and a tool such as modlr can
inspect, edit, and round-trip the same file independently. This note proposes the file
representation, compares two places the save/load entry points could live, and lists
what Russell needs to decide before anyone implements it.

## 1. What already exists

The framing #93 asks for is already built, just not yet exposed as a file. A `Datum` is
a schema identifier plus a [`Code`](../src/Core/Code.cs), and
[`DatumPackRat`](../src/Core/Internal/PackRats/DatumPackRat.cs) (registered under
`CoreSchema.Datum`) already packs exactly that:

```
schema id (Guid)  →  code length (EfficientWholeNumber31)  →  code bits, exact, no padding
```

The length is read from `Code.Length` when packing, never supplied separately, so it
cannot disagree with what was actually written — the same property
[`ontology-draft-datum.md`](ontology-draft-datum.md) asks of this kind of framing. The
code's bits are written and read exactly, including a code that ends partway through a
byte; nothing about `DatumPackRat` assumes byte alignment.

[`BitStream`](../src/Core/BitStream.cs) already does the work a *file* needs on top of
that: `Dispose` zero-pads a trailing partial byte so the underlying stream ends on a byte
boundary, and `ReadBits` never guesses how many trailing bits are padding — the caller
(here, `DatumPackRat`, from the length it just read) says exactly how many bits to ask
for, so pad bits are simply never requested. `IPiedPiper` already has one precedent for
this exact shape: `SaveCodeToByteArray` / `LoadCodeFromByteArray` wrap a `Code` the same
way, through `StreamBitWriter` / `StreamBitReader`, into a byte array.

**Recommendation:** a `.datum` file is nothing more than a `Datum` packed under
`CoreSchema.Datum`, written through a `StreamBitWriter` over the file's bytes, with no
added file-level header. The schema identifier and the exact bit count are already
explicit fields inside that framing, which is everything the acceptance criteria ask
to be preserved.

## 2. Worked example (non-byte-aligned)

Schema id `4f6a1b2c-0000-0000-0000-000000000001`, code `10110110101` (11 bits — not a
multiple of 8). Packing this `Datum` through `StreamBitWriter` and disposing it produces
exactly this 19-byte file (verified by actually packing and unpacking it, not by hand):

```
2C 1B 6A 4F 00 00 00 00 00 00 00 00 00 00 00 01 3B 6D 05
└──────── 16 bytes: schema id (Guid) ────────┘ │  │  │
                                                │  │  └─ byte 19: 3 code bits + 5 zero pad bits
                                                │  └──── byte 18: 8 code bits
                                                └─────── byte 17: length field (8 bits: marker "110" + 11-4=7)
```

- Bytes 1–16 are the schema id, in `Guid`'s own byte layout — ordinary and byte-aligned.
- Byte 17 is the length field: `EfficientWholeNumber31` encodes 11 as marker `110`
  (3 bits) plus 7 in 5 data bits, all 8 bits landing byte-aligned since 16 bytes precede
  it.
- The 11 code bits start at bit 137 and run through bit 147 — 8 bits fill byte 18, and
  the remaining 3 land in the low 3 bits of byte 19.
- The high 5 bits of byte 19 (`00000`) are pad, added by `Dispose` when it flushed the
  last partial byte. They are not part of the code and are never claimed to be: the
  length field says 11, so a reader asks for exactly 11 bits and stops. Loading this
  file and asking `Unpack<M>` returns the same 11-bit code and the same schema id.

## 3. Padding, truncation, and malformed input

**Padding.** Added once, at the very end, by `BitStream.Dispose` zero-padding the final
partial byte. It is never a field — a reader never reads it, because it never asks for
more bits than the length field names.

**Truncation.** If the file is shorter than the framing claims — the length field says
40 bits but only 20 remain — `StreamBitReader.ReadBits` throws `EndOfStreamException`,
which faults the reader (per `BitStream`'s documented fault behavior). A truncated
`.datum` file surfaces as that exception, not as a wrong or partial `Datum`.

**Unknown schema.** Not malformed. Per the ontology, an unread datum is still a datum:
loading a file whose schema id nobody has registered a pack rat for still succeeds —
`DatumPackRat` never consults the pack rat registry for the *payload's* schema, only for
`CoreSchema.Guid` and `CoreSchema.EfficientWholeNumber31`, both always registered by
`RegisterCorePackRats`. The caller gets back a `Datum` it can copy, hash, and compare.
Only `Unpack<M>` can fail on it, and only when asked to interpret it.

## 4. Entry point: `IPiedPiper` vs. a separate file API

Two shapes were considered for where `SaveDatum...` / `LoadDatum...` lives.

**Extend `IPiedPiper`** with `SaveDatumToFile(string path, Datum datum)` and
`LoadDatumFromFile(string path)` (or a byte-array pair, mirroring the exact precedent
`SaveCodeToByteArray` / `LoadCodeFromByteArray` already set). Consumers already hold an
`IPiedPiper` for everything else pack/unpack-related; this keeps one injected,
discoverable entry point and matches the one precedent this library has already chosen
for this exact problem.

**A separate file API in `Data.Core`** (e.g. a static `DatumFile` helper) would still need
an `IPiedPiper` passed in — packing the length field and the schema id requires the core
pack rats, and interpreting the payload later requires the caller's own registry — so it
would not remove a dependency, only add a second place to look for the same operation.

**Recommendation:** extend `IPiedPiper`, alongside `SaveCodeToByteArray` /
`LoadCodeFromByteArray`, rather than introduce a second file API.

**Where schema lookup happens.** Loading a `.datum` file never looks up the payload's
schema at all — it only needs the two core schemas above. Schema lookup happens later and
separately, inside `Datum.Unpack<M>(piedPiper)`, which calls
`piedPiper.UnpackModel(code, schemaId)` against whichever pack rats *that caller's*
`IPiedPiper` instance happens to have registered. This is why a `.datum` file written by
one app loads successfully in a completely different app that has never heard of the
original schema: load always succeeds; only `Unpack` can fail, and only there.

## 5. Decisions for Russell

1. **File-level magic/version.** This note recommends none — the framing is already
   self-describing (schema id first, explicit length). `TapeHeader` carries a
   human-readable `TAPE|v1|...` magic for a different reason (so `cat`/`head` show
   something, and so a tape series can be identified before anything is parsed). Does a
   single-datum file need the same, or is self-describing framing enough for v1?
2. **Entry point shape.** `SaveDatumToFile(string path, Datum)` /
   `LoadDatumFromFile(string path)` directly on `IPiedPiper`, or byte-array-returning
   methods (mirroring `SaveCodeToByteArray` / `LoadCodeFromByteArray` exactly) with thin
   file-path wrappers layered separately?
3. **Truncation's exception surface.** Is propagating `EndOfStreamException` (as
   `BitStream` already documents and `DatumPackRat` inherits for free) an acceptable
   public contract for v1, or should a `.datum`-specific exception wrap it?
4. **Settings-file demonstration.** #93's fourth acceptance criterion asks for a worked
   app-settings example (load, change, save, load again). Scope that into the same PR as
   the implementation, or treat it as a follow-up once save/load exist?

## 6. Explicitly out of scope here

No wire format, public signature, or package contract changes in this note or this PR —
this is documentation only, and the recommendation above is provisional pending Russell's
decisions in §5.
