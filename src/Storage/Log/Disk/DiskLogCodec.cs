using BigRedProf.Data.Core;
using System;
using System.IO;
using System.Security.Cryptography;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Binary encoding for disk-log definition, manifest, and digest records.
	/// </summary>
	internal static class DiskLogCodec
	{
		#region constants
		private static readonly byte[] DefinitionMagic = new byte[] { (byte)'B', (byte)'R', (byte)'L', (byte)'D' };
		private static readonly byte[] ManifestMagic = new byte[] { (byte)'B', (byte)'R', (byte)'L', (byte)'M' };
		private static readonly byte[] DigestMagic = new byte[] { (byte)'B', (byte)'R', (byte)'L', (byte)'G' };
		private static readonly byte[] SegmentChecksumMagic = new byte[] { (byte)'B', (byte)'R', (byte)'L', (byte)'C' };
		private const int FormatVersion = 4;
		private const int Sha256DigestByteCount = 32;
		#endregion

		#region functions
		/// <summary>
		/// Encodes an immutable definition and incarnation.
		/// </summary>
		/// <param name="definition">The definition. Must not be null.</param>
		/// <param name="incarnationId">The replica incarnation.</param>
		/// <returns>The encoded bytes.</returns>
		public static byte[] EncodeDefinition(
			LogDefinition definition,
			Guid incarnationId
		)
		{
			if(definition == null)
				throw new ArgumentNullException(nameof(definition));

			using(MemoryStream stream = new MemoryStream())
			{
				WriteBytes(stream, DefinitionMagic);
				WriteInt32(stream, FormatVersion);
				WriteGuid(stream, definition.LogId);
				WriteInt64(stream, definition.SegmentCapacityBits);
				WriteInt32(stream, definition.IntegrityVersion);
				WriteGuid(stream, incarnationId);
				return Seal(stream);
			}
		}

		/// <summary>
		/// Decodes a definition record.
		/// </summary>
		/// <param name="bytes">The encoded bytes. Must not be null.</param>
		/// <param name="incarnationId">The decoded incarnation.</param>
		/// <returns>The definition.</returns>
		public static LogDefinition DecodeDefinition(
			byte[] bytes,
			out Guid incarnationId
		)
		{
			if(bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			using(MemoryStream stream = Unseal(bytes))
			{
				RequireMagic(stream, DefinitionMagic, "definition");
				RequireVersion(stream, "definition");
				Guid logId = ReadGuid(stream);
				long capacity = ReadInt64(stream);
				int integrityVersion = ReadInt32(stream);
				incarnationId = ReadGuid(stream);
				RequireEnd(stream, "definition");

				try
				{
					return new LogDefinition(logId, capacity, integrityVersion);
				}
				catch(Exception exception)
				{
					throw new LogCorruptStorageException(
						"The stored log definition is invalid.",
						exception
					);
				}
			}
		}

		/// <summary>
		/// Encodes committed length and writer token.
		/// </summary>
		/// <param name="incarnationId">The replica incarnation.</param>
		/// <param name="committedBitLength">The committed length.</param>
		/// <param name="writerToken">The current writer token. Must not be null.</param>
		/// <param name="tail">The committed bits of the unfinished block. Must not be null.</param>
		/// <param name="openSegmentChecksum">The checksum of the committed bytes in the
		/// currently open segment. Must not be null.</param>
		/// <param name="lastSealedSegmentChecksum">The content checksum of the most recently
		/// sealed segment, or a baseline placeholder when no segment has sealed yet. Must not
		/// be null.</param>
		/// <returns>The encoded bytes.</returns>
		public static byte[] EncodeManifest(
			Guid incarnationId,
			long committedBitLength,
			Code writerToken,
			Code tail,
			Multihash openSegmentChecksum,
			Multihash lastSealedSegmentChecksum
		)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			if(tail == null)
				throw new ArgumentNullException(nameof(tail));
			if(openSegmentChecksum == null)
				throw new ArgumentNullException(nameof(openSegmentChecksum));
			if(lastSealedSegmentChecksum == null)
				throw new ArgumentNullException(nameof(lastSealedSegmentChecksum));
			if(committedBitLength < 0)
			{
				throw new LogInvalidRangeException(
					"Committed length cannot be negative."
				);
			}

			using(MemoryStream stream = new MemoryStream())
			{
				WriteBytes(stream, ManifestMagic);
				WriteInt32(stream, FormatVersion);
				WriteGuid(stream, incarnationId);
				WriteInt64(stream, committedBitLength);
				WriteCode(stream, writerToken);
				WriteCode(stream, tail);
				WriteDigest(stream, openSegmentChecksum);
				WriteDigest(stream, lastSealedSegmentChecksum);
				return Seal(stream);
			}
		}

		/// <summary>
		/// Decodes a manifest record.
		/// </summary>
		/// <param name="bytes">The encoded bytes. Must not be null.</param>
		/// <param name="incarnationId">The decoded incarnation.</param>
		/// <param name="committedBitLength">The decoded committed length.</param>
		/// <param name="tail">The decoded bits of the unfinished block.</param>
		/// <param name="openSegmentChecksum">The decoded checksum of the committed bytes
		/// in the currently open segment.</param>
		/// <param name="lastSealedSegmentChecksum">The decoded content checksum of the most
		/// recently sealed segment, or a baseline placeholder when none has sealed yet.</param>
		/// <returns>The writer token.</returns>
		public static Code DecodeManifest(
			byte[] bytes,
			out Guid incarnationId,
			out long committedBitLength,
			out Code tail,
			out Multihash openSegmentChecksum,
			out Multihash lastSealedSegmentChecksum
		)
		{
			if(bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			using(MemoryStream stream = Unseal(bytes))
			{
				RequireMagic(stream, ManifestMagic, "manifest");
				RequireVersion(stream, "manifest");
				incarnationId = ReadGuid(stream);
				committedBitLength = ReadInt64(stream);
				if(committedBitLength < 0)
				{
					throw new LogCorruptStorageException(
						"The stored committed length is negative."
					);
				}

				Code writerToken = ReadCode(stream);
				tail = ReadCode(stream);
				openSegmentChecksum = ReadDigest(stream);
				lastSealedSegmentChecksum = ReadDigest(stream);
				RequireEnd(stream, "manifest");
				return writerToken;
			}
		}

		/// <summary>
		/// Encodes sealed-segment digest evidence.
		/// </summary>
		/// <param name="digests">The digests. Must not be null.</param>
		/// <returns>The encoded bytes.</returns>
		public static byte[] EncodeDigests(SegmentDigests digests)
		{
			if(digests == null)
				throw new ArgumentNullException(nameof(digests));

			using(MemoryStream stream = new MemoryStream())
			{
				WriteBytes(stream, DigestMagic);
				WriteInt32(stream, FormatVersion);
				WriteInt64(stream, digests.SegmentNumber);
				WriteDigest(stream, digests.Content);
				WriteDigest(stream, digests.Parent);
				WriteDigest(stream, digests.Head);
				return Seal(stream);
			}
		}

		/// <summary>
		/// Decodes sealed-segment digest evidence.
		/// </summary>
		/// <param name="bytes">The encoded bytes. Must not be null.</param>
		/// <param name="expectedSegmentNumber">The segment number the file must name.</param>
		/// <returns>The digests.</returns>
		public static SegmentDigests DecodeDigests(
			byte[] bytes,
			long expectedSegmentNumber
		)
		{
			if(bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			using(MemoryStream stream = Unseal(bytes))
			{
				RequireMagic(stream, DigestMagic, "digest");
				RequireVersion(stream, "digest");
				long segmentNumber = ReadInt64(stream);
				if(segmentNumber != expectedSegmentNumber)
				{
					throw new LogCorruptStorageException(
						"The stored digest record names a different segment."
					);
				}

				Multihash content = ReadDigest(stream);
				Multihash parent = ReadDigest(stream);
				Multihash head = ReadDigest(stream);
				RequireEnd(stream, "digest");
				return new SegmentDigests(segmentNumber, content, parent, head);
			}
		}

		/// <summary>
		/// Encodes the automatic content checksum captured the instant a segment seals.
		/// Distinct from <see cref="EncodeDigests"/>, which stores opt-in replication
		/// evidence; this record exists purely so a later read can re-verify a sealed
		/// segment it has not yet checked in this incarnation.
		/// </summary>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		/// <param name="checksum">The segment's content checksum. Must not be null.</param>
		/// <returns>The encoded bytes.</returns>
		public static byte[] EncodeSegmentChecksum(
			long segmentNumber,
			Multihash checksum
		)
		{
			if(checksum == null)
				throw new ArgumentNullException(nameof(checksum));

			using(MemoryStream stream = new MemoryStream())
			{
				WriteBytes(stream, SegmentChecksumMagic);
				WriteInt32(stream, FormatVersion);
				WriteInt64(stream, segmentNumber);
				WriteDigest(stream, checksum);
				return Seal(stream);
			}
		}

		/// <summary>
		/// Decodes an automatic sealed-segment checksum record.
		/// </summary>
		/// <param name="bytes">The encoded bytes. Must not be null.</param>
		/// <param name="expectedSegmentNumber">The segment number the file must name.</param>
		/// <returns>The segment's content checksum.</returns>
		public static Multihash DecodeSegmentChecksum(
			byte[] bytes,
			long expectedSegmentNumber
		)
		{
			if(bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			using(MemoryStream stream = Unseal(bytes))
			{
				RequireMagic(stream, SegmentChecksumMagic, "sealed segment checksum");
				RequireVersion(stream, "sealed segment checksum");
				long segmentNumber = ReadInt64(stream);
				if(segmentNumber != expectedSegmentNumber)
				{
					throw new LogCorruptStorageException(
						"The stored sealed segment checksum record names a different segment."
					);
				}

				Multihash checksum = ReadDigest(stream);
				RequireEnd(stream, "sealed segment checksum");
				return checksum;
			}
		}
		#endregion

		#region private methods
		private static byte[] Seal(MemoryStream stream)
		{
			// Metadata decides which bits are committed, so damage to it must never pass unnoticed.
			byte[] record = stream.ToArray();
			byte[] sealedRecord = new byte[record.Length + Sha256DigestByteCount];
			using(SHA256 sha256 = SHA256.Create())
			{
				record.CopyTo(sealedRecord, 0);
				sha256.ComputeHash(record).CopyTo(sealedRecord, record.Length);
				return sealedRecord;
			}
		}

		private static MemoryStream Unseal(byte[] bytes)
		{
			int recordLength = bytes.Length - Sha256DigestByteCount;
			if(recordLength < 0)
				throw new LogCorruptStorageException("A stored metadata record is too short.");

			using(SHA256 sha256 = SHA256.Create())
			{
				byte[] actual = sha256.ComputeHash(bytes, 0, recordLength);
				if(!bytes.AsSpan(recordLength).SequenceEqual(actual))
				{
					throw new LogCorruptStorageException(
						"A stored metadata record does not match its checksum."
					);
				}
			}

			return new MemoryStream(bytes, 0, recordLength, false);
		}

		private static void WriteCode(
			Stream stream,
			Code code
		)
		{
			WriteInt32(stream, code.Length);
			byte[] packed = code.ToByteArray();
			WriteBytes(stream, packed);
		}

		private static Code ReadCode(Stream stream)
		{
			int bitLength = ReadInt32(stream);
			if(bitLength < 0 || bitLength > Code.MaxLength)
			{
				throw new LogCorruptStorageException(
					"The stored writer token length is invalid."
				);
			}

			int packedLength = (bitLength + 7) / 8;
			byte[] packed = ReadExact(stream, packedLength);
			return new Code(packed, bitLength);
		}

		private static void WriteDigest(
			Stream stream,
			Multihash digest
		)
		{
			byte[] bytes = digest.Digest;
			if(bytes.Length != Sha256DigestByteCount)
			{
				throw new LogCorruptStorageException(
					"A digest record must carry a 32-byte SHA-256 digest."
				);
			}

			WriteBytes(stream, bytes);
		}

		private static Multihash ReadDigest(Stream stream)
		{
			byte[] bytes = ReadExact(stream, Sha256DigestByteCount);
			return LogIntegrityProfile.FromSha256Digest(bytes);
		}

		private static void RequireMagic(
			Stream stream,
			byte[] magic,
			string recordName
		)
		{
			byte[] actual = ReadExact(stream, magic.Length);
			for(int i = 0; i < magic.Length; ++i)
			{
				if(actual[i] != magic[i])
				{
					throw new LogCorruptStorageException(
						"The stored " + recordName + " record has an unrecognized format."
					);
				}
			}
		}

		private static void RequireVersion(
			Stream stream,
			string recordName
		)
		{
			int version = ReadInt32(stream);
			if(version != FormatVersion)
			{
				throw new LogCorruptStorageException(
					"The stored " + recordName + " record uses an unsupported version."
				);
			}
		}

		private static void RequireEnd(
			Stream stream,
			string recordName
		)
		{
			if(stream.Position != stream.Length)
			{
				throw new LogCorruptStorageException(
					"The stored " + recordName + " record has trailing bytes."
				);
			}
		}

		private static void WriteGuid(
			Stream stream,
			Guid value
		)
		{
			WriteBytes(stream, value.ToByteArray());
		}

		private static Guid ReadGuid(Stream stream)
		{
			return new Guid(ReadExact(stream, 16));
		}

		private static void WriteInt32(
			Stream stream,
			int value
		)
		{
			byte[] bytes = new byte[4];
			bytes[0] = (byte)value;
			bytes[1] = (byte)(value >> 8);
			bytes[2] = (byte)(value >> 16);
			bytes[3] = (byte)(value >> 24);
			WriteBytes(stream, bytes);
		}

		private static int ReadInt32(Stream stream)
		{
			byte[] bytes = ReadExact(stream, 4);
			return bytes[0]
				| (bytes[1] << 8)
				| (bytes[2] << 16)
				| (bytes[3] << 24);
		}

		private static void WriteInt64(
			Stream stream,
			long value
		)
		{
			byte[] bytes = new byte[8];
			ulong unsignedValue = (ulong)value;
			bytes[0] = (byte)unsignedValue;
			bytes[1] = (byte)(unsignedValue >> 8);
			bytes[2] = (byte)(unsignedValue >> 16);
			bytes[3] = (byte)(unsignedValue >> 24);
			bytes[4] = (byte)(unsignedValue >> 32);
			bytes[5] = (byte)(unsignedValue >> 40);
			bytes[6] = (byte)(unsignedValue >> 48);
			bytes[7] = (byte)(unsignedValue >> 56);
			WriteBytes(stream, bytes);
		}

		private static long ReadInt64(Stream stream)
		{
			byte[] bytes = ReadExact(stream, 8);
			ulong unsignedValue = bytes[0]
				| ((ulong)bytes[1] << 8)
				| ((ulong)bytes[2] << 16)
				| ((ulong)bytes[3] << 24)
				| ((ulong)bytes[4] << 32)
				| ((ulong)bytes[5] << 40)
				| ((ulong)bytes[6] << 48)
				| ((ulong)bytes[7] << 56);
			return (long)unsignedValue;
		}

		private static void WriteBytes(
			Stream stream,
			byte[] bytes
		)
		{
			stream.Write(bytes, 0, bytes.Length);
		}

		private static byte[] ReadExact(
			Stream stream,
			int count
		)
		{
			byte[] bytes = new byte[count];
			int read = 0;
			while(read < count)
			{
				int chunk = stream.Read(bytes, read, count - read);
				if(chunk == 0)
				{
					throw new LogCorruptStorageException(
						"A metadata record ended before its declared length."
					);
				}

				read += chunk;
			}

			return bytes;
		}
		#endregion
	}
}
