# BigRedProf.Data.Tape.S3

An S3-backed `TapeProvider` for [`BigRedProf.Data.Tape`](../Tape/README.md), packaged
separately so installing the core Tape library never pulls in the AWS SDK.

## Usage

```csharp
using BigRedProf.Data.Tape.Libraries;

// Normal AWS SDK credential resolution (environment variables, shared
// config/credentials files, or the host's IAM role) and the default region.
S3Library library = new S3Library("my-backup-bucket", keyPrefix: "tapes/");
```

To control the client directly — a specific region, an S3-compatible endpoint, or a
test double — construct and pass an `IAmazonS3`:

```csharp
using Amazon.S3;
using BigRedProf.Data.Tape.Libraries;

IAmazonS3 s3Client = new AmazonS3Client(RegionEndpoint.USWest2);
S3Library library = new S3Library(s3Client, "my-backup-bucket", keyPrefix: "tapes/");
```

`S3TapeProvider` is the lower-level type `S3Library` wraps, for callers that already
have a `Librarian` or want to pass a `TapeProvider` directly.

## Object key mapping

Each tape occupies two objects under the configured bucket and key prefix:

| Content | Key |
|---|---|
| Tape content | `{prefix}{tapeId}.tape` |
| Tape label | `{prefix}labels/{tapeId}.label` |

`{tapeId}` is the tape's GUID in its standard hyphenated form (`00000000-0000-0000-0000-000000000000`
format). Keys are derived entirely from the tape ID, so reopening an `S3Library` against
the same bucket and prefix finds every tape written by a prior session — enumeration
lists objects under `{prefix}` and reads back any key matching `{prefix}{guid}.tape`.

No separate manifest or index object is written; the bucket listing is the index.

## A provider, not a cache

S3 objects cannot be partially overwritten. `WriteTapeInternal` downloads the tape's
current content object, overlays the new bytes in memory, and re-uploads the whole
object. That is correct — a write lands exactly where `TapeProvider` says it should —
but it means every write re-transfers everything written to the tape so far. That cost
is fine for the frame-sized writes `BackupWizard` makes against modest tapes; it does
not scale to tapes approaching the 125MB maximum, which is why a write-back cache (and
the read-side cost of re-fetching a label per lookup) is called out as follow-on work
against the parent architecture issue, not solved here.

## Minimal IAM permissions

The provider only ever creates, reads, and overwrites objects — it never deletes one.
A policy scoped to the bucket and prefix in use needs:

```json
{
	"Version": "2012-10-17",
	"Statement": [
		{
			"Effect": "Allow",
			"Action": [
				"s3:GetObject",
				"s3:PutObject",
				"s3:ListBucket"
			],
			"Resource": [
				"arn:aws:s3:::my-backup-bucket",
				"arn:aws:s3:::my-backup-bucket/tapes/*"
			]
		}
	]
}
```

`s3:ListBucket` is granted on the bucket resource itself (not the object prefix) because
that is how S3 models listing; scope it further with an `s3:prefix` condition if the
bucket is shared with other prefixes.
