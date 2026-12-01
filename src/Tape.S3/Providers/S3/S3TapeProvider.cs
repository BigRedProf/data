using Amazon.S3;
using Amazon.S3.Model;
using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;

namespace BigRedProf.Data.Tape.Providers.S3
{
	/// <summary>
	/// A <see cref="TapeProvider"/> backed by objects in an S3 bucket.
	/// </summary>
	/// <remarks>
	/// S3 objects have no partial-write API, so <see cref="WriteTapeInternal"/> downloads the
	/// current object, overlays the new bytes in memory, and uploads the whole object back. That
	/// is fine for the frame-sized writes BackupWizard makes against small-to-medium tapes, but it
	/// means every write re-transfers the entire tape content written so far, which does not scale
	/// to tapes approaching the 125MB maximum. A write-back cache that avoids this is tracked
	/// against the parent issue (#87), not this provider.
	/// </remarks>
	public class S3TapeProvider : TapeProvider
	{
		#region constants
			private const int MaxTapeByteLength = Tape.MaxContentLength / 8;

			/// <summary>
			/// The sub-prefix labels live under, keeping them out of the way of a listing that
			/// only wants tape content keys.
			/// </summary>
			private const string LabelKeySegment = "labels/";

			private const string ContentKeyExtension = ".tape";
			private const string LabelKeyExtension = ".label";
		#endregion

		#region fields
			private readonly IAmazonS3 _s3Client;
			private readonly string _bucketName;
			private readonly string _keyPrefix;
		#endregion

		#region constructors
			/// <summary>
			/// Creates a provider that builds its own <see cref="AmazonS3Client"/> using the AWS
			/// SDK's normal credential and region resolution (environment variables, shared
			/// config/credentials files, or the host's IAM role).
			/// </summary>
			public S3TapeProvider(string bucketName)
				: this((IPiedPiper?)null, bucketName, null)
			{
			}

			/// <summary>
			/// Creates a provider that builds its own <see cref="AmazonS3Client"/>, storing tapes
			/// under <paramref name="keyPrefix"/> within the bucket.
			/// </summary>
			public S3TapeProvider(string bucketName, string? keyPrefix)
				: this((IPiedPiper?)null, bucketName, keyPrefix)
			{
			}

			public S3TapeProvider(IPiedPiper? piedPiper, string bucketName, string? keyPrefix)
				: this(piedPiper, new AmazonS3Client(), bucketName, keyPrefix)
			{
			}

			/// <summary>
			/// Creates a provider against a caller-supplied S3 client, which may be a real
			/// <see cref="AmazonS3Client"/> (configured for a specific region, endpoint, or
			/// credentials) or a test double.
			/// </summary>
			public S3TapeProvider(IAmazonS3 s3Client, string bucketName)
				: this((IPiedPiper?)null, s3Client, bucketName, null)
			{
			}

			public S3TapeProvider(IAmazonS3 s3Client, string bucketName, string? keyPrefix)
				: this((IPiedPiper?)null, s3Client, bucketName, keyPrefix)
			{
			}

			public S3TapeProvider(IPiedPiper? piedPiper, IAmazonS3 s3Client, string bucketName, string? keyPrefix)
				: base(piedPiper)
			{
				if (s3Client == null)
					throw new ArgumentNullException(nameof(s3Client));

				if (string.IsNullOrWhiteSpace(bucketName))
					throw new ArgumentException("Bucket name cannot be null or whitespace.", nameof(bucketName));

				_s3Client = s3Client;
				_bucketName = bucketName;
				_keyPrefix = NormalizeKeyPrefix(keyPrefix);
			}
		#endregion

		#region TapeProvider methods
			public override bool TryFetchTapeInternal(Guid tapeId, out Tape? tape)
			{
				if (tapeId == Guid.Empty)
					throw new ArgumentException("Tape ID cannot be empty.", nameof(tapeId));

				if (!RunSync(() => TryGetContentLengthAsync(tapeId)).Exists)
				{
					tape = null;
					return false;
				}

				tape = CreateTape(this, tapeId);
				return true;
			}

			public override IEnumerable<Tape> FetchAllTapesInternal()
			{
				foreach (Guid tapeId in RunSync(ListTapeIdsAsync))
					yield return CreateTape(this, tapeId);
			}

			public override byte[] ReadTapeInternal(Guid tapeId, int byteOffset, int byteLength)
			{
				if (tapeId == Guid.Empty)
					throw new ArgumentException("Tape ID cannot be empty.", nameof(tapeId));

				if (byteOffset < 0)
					throw new ArgumentOutOfRangeException(nameof(byteOffset), "Byte offset cannot be negative.");

				if (byteLength < 0)
					throw new ArgumentOutOfRangeException(nameof(byteLength), "Byte length cannot be negative.");

				return RunSync(() => ReadTapeAsync(tapeId, byteOffset, byteLength));
			}

			public override byte[] ReadLabelInternal(Guid tapeId)
			{
				if (tapeId == Guid.Empty)
					throw new ArgumentException("Tape ID cannot be empty.", nameof(tapeId));

				return RunSync(() => GetObjectBytesAsync(GetLabelKey(tapeId)))
					?? throw new KeyNotFoundException($"Label for tape ID '{tapeId}' not found.");
			}

			public override void WriteTapeInternal(Guid tapeId, byte[] data, int byteOffset, int byteLength)
			{
				if (tapeId == Guid.Empty)
					throw new ArgumentException("Tape ID cannot be empty.", nameof(tapeId));

				if (data == null)
					throw new ArgumentNullException(nameof(data));

				if (byteOffset < 0)
					throw new ArgumentOutOfRangeException(nameof(byteOffset), "Byte offset cannot be negative.");

				if (byteLength < 0 || byteLength > data.Length)
					throw new ArgumentOutOfRangeException(nameof(byteLength), "Byte length must be non-negative and no more than the data.");

				if ((long)byteOffset + byteLength > MaxTapeByteLength)
					throw new ArgumentOutOfRangeException(nameof(byteLength), "A write cannot go past the end of the tape.");

				if (byteLength == 0)
					return;

				RunSync(() => WriteTapeAsync(tapeId, data, byteOffset, byteLength));
			}

			public override void WriteLabelInternal(Guid tapeId, byte[] data)
			{
				if (tapeId == Guid.Empty)
					throw new ArgumentException("Tape ID cannot be empty.", nameof(tapeId));

				if (data == null)
					throw new ArgumentNullException(nameof(data));

				RunSync(() => PutObjectBytesAsync(GetLabelKey(tapeId), data));
			}

			public override void AddTapeInternal(Tape tape)
			{
				if (tape == null)
					throw new ArgumentNullException(nameof(tape));

				RunSync(() => AddTapeAsync(tape.Id));
			}
		#endregion

		#region private methods
			private async Task<byte[]> ReadTapeAsync(Guid tapeId, int byteOffset, int byteLength)
			{
				byte[] resultBytes = new byte[byteLength];

				(bool exists, long contentLength) = await TryGetContentLengthAsync(tapeId).ConfigureAwait(false);
				if (!exists)
					throw new KeyNotFoundException($"Tape with ID '{tapeId}' not found.");

				long availableByteLength = contentLength - byteOffset;
				if (availableByteLength <= 0 || byteLength == 0)
					return resultBytes;

				int readableByteLength = (int)Math.Min(availableByteLength, byteLength);

				GetObjectRequest request = new GetObjectRequest
				{
					BucketName = _bucketName,
					Key = GetContentKey(tapeId),
					ByteRange = new ByteRange(byteOffset, byteOffset + readableByteLength - 1)
				};

				using (GetObjectResponse response = await _s3Client.GetObjectAsync(request).ConfigureAwait(false))
				using (MemoryStream buffer = new MemoryStream())
				{
					await response.ResponseStream.CopyToAsync(buffer).ConfigureAwait(false);
					buffer.ToArray().CopyTo(resultBytes, 0);
				}

				return resultBytes;
			}

			private async Task WriteTapeAsync(Guid tapeId, byte[] data, int byteOffset, int byteLength)
			{
				(bool exists, long contentLength) = await TryGetContentLengthAsync(tapeId).ConfigureAwait(false);
				if (!exists)
					throw new KeyNotFoundException($"Tape with ID '{tapeId}' not found.");

				long newContentLength = Math.Max(contentLength, (long)byteOffset + byteLength);

				byte[] mergedBytes = new byte[newContentLength];
				if (contentLength > 0)
				{
					byte[] existingBytes = await GetObjectBytesAsync(GetContentKey(tapeId)).ConfigureAwait(false)
						?? throw new KeyNotFoundException($"Tape with ID '{tapeId}' not found.");
					Array.Copy(existingBytes, mergedBytes, existingBytes.Length);
				}

				Array.Copy(data, 0, mergedBytes, byteOffset, byteLength);

				await PutObjectBytesAsync(GetContentKey(tapeId), mergedBytes).ConfigureAwait(false);
			}

			private async Task AddTapeAsync(Guid tapeId)
			{
				await PutObjectBytesAsync(GetContentKey(tapeId), Array.Empty<byte>()).ConfigureAwait(false);
				await PutObjectBytesAsync(GetLabelKey(tapeId), Array.Empty<byte>()).ConfigureAwait(false);
			}

			private async Task<IReadOnlyList<Guid>> ListTapeIdsAsync()
			{
				List<Guid> tapeIds = new List<Guid>();

				string? continuationToken = null;
				do
				{
					ListObjectsV2Request request = new ListObjectsV2Request
					{
						BucketName = _bucketName,
						Prefix = _keyPrefix,
						ContinuationToken = continuationToken
					};

					ListObjectsV2Response response = await _s3Client.ListObjectsV2Async(request).ConfigureAwait(false);
					foreach (S3Object s3Object in response.S3Objects)
					{
						if (TryParseTapeIdFromContentKey(s3Object.Key, out Guid tapeId))
							tapeIds.Add(tapeId);
					}

					continuationToken = response.IsTruncated ? response.NextContinuationToken : null;
				}
				while (continuationToken != null);

				return tapeIds;
			}

			private bool TryParseTapeIdFromContentKey(string key, out Guid tapeId)
			{
				tapeId = Guid.Empty;

				if (!key.StartsWith(_keyPrefix, StringComparison.Ordinal))
					return false;

				string relativeKey = key.Substring(_keyPrefix.Length);
				if (relativeKey.StartsWith(LabelKeySegment, StringComparison.Ordinal))
					return false;

				if (!relativeKey.EndsWith(ContentKeyExtension, StringComparison.Ordinal))
					return false;

				string candidate = relativeKey.Substring(0, relativeKey.Length - ContentKeyExtension.Length);
				return Guid.TryParse(candidate, out tapeId);
			}

			private async Task<(bool Exists, long Length)> TryGetContentLengthAsync(Guid tapeId)
			{
				return await TryGetObjectLengthAsync(GetContentKey(tapeId)).ConfigureAwait(false);
			}

			private async Task<(bool Exists, long Length)> TryGetObjectLengthAsync(string key)
			{
				try
				{
					GetObjectMetadataRequest request = new GetObjectMetadataRequest
					{
						BucketName = _bucketName,
						Key = key
					};

					GetObjectMetadataResponse response = await _s3Client.GetObjectMetadataAsync(request).ConfigureAwait(false);
					return (true, response.ContentLength);
				}
				catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
				{
					return (false, 0);
				}
			}

			private async Task<byte[]?> GetObjectBytesAsync(string key)
			{
				try
				{
					GetObjectRequest request = new GetObjectRequest
					{
						BucketName = _bucketName,
						Key = key
					};

					using (GetObjectResponse response = await _s3Client.GetObjectAsync(request).ConfigureAwait(false))
					using (MemoryStream buffer = new MemoryStream())
					{
						await response.ResponseStream.CopyToAsync(buffer).ConfigureAwait(false);
						return buffer.ToArray();
					}
				}
				catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
				{
					return null;
				}
			}

			private async Task PutObjectBytesAsync(string key, byte[] data)
			{
				using (MemoryStream inputStream = new MemoryStream(data))
				{
					PutObjectRequest request = new PutObjectRequest
					{
						BucketName = _bucketName,
						Key = key,
						InputStream = inputStream,
						AutoCloseStream = false
					};

					await _s3Client.PutObjectAsync(request).ConfigureAwait(false);
				}
			}

			private string GetContentKey(Guid tapeId)
			{
				return $"{_keyPrefix}{tapeId:D}{ContentKeyExtension}";
			}

			private string GetLabelKey(Guid tapeId)
			{
				return $"{_keyPrefix}{LabelKeySegment}{tapeId:D}{LabelKeyExtension}";
			}

			private static string NormalizeKeyPrefix(string? keyPrefix)
			{
				if (string.IsNullOrEmpty(keyPrefix))
					return string.Empty;

				string trimmed = keyPrefix.TrimStart('/');
				return trimmed.EndsWith("/", StringComparison.Ordinal) ? trimmed : trimmed + "/";
			}

			private static T RunSync<T>(Func<Task<T>> asyncFunc)
			{
				return Task.Run(asyncFunc).GetAwaiter().GetResult();
			}

			private static void RunSync(Func<Task> asyncFunc)
			{
				Task.Run(asyncFunc).GetAwaiter().GetResult();
			}
		#endregion
	}
}
