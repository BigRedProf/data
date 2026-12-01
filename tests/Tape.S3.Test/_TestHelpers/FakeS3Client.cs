using Amazon.S3;
using Amazon.S3.Model;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Tape.S3.Test._TestHelpers
{
	/// <summary>
	/// A stateful fake of <see cref="IAmazonS3"/>, backed by an in-memory dictionary of key to
	/// bytes. Covers only the handful of calls <see cref="Providers.S3.S3TapeProvider"/> makes:
	/// put, get (with an optional byte range), head (for content length), and listing.
	/// </summary>
	internal static class FakeS3Client
	{
		#region functions
			public static IAmazonS3 Create(Dictionary<string, byte[]> objects)
			{
				Mock<IAmazonS3> mock = new Mock<IAmazonS3>();

				mock
					.Setup(client => client.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
					.Returns((PutObjectRequest request, CancellationToken token) => Task.FromResult(PutObject(objects, request)));

				mock
					.Setup(client => client.GetObjectAsync(It.IsAny<GetObjectRequest>(), It.IsAny<CancellationToken>()))
					.Returns((GetObjectRequest request, CancellationToken token) => Task.FromResult(GetObject(objects, request)));

				mock
					.Setup(client => client.GetObjectMetadataAsync(It.IsAny<GetObjectMetadataRequest>(), It.IsAny<CancellationToken>()))
					.Returns((GetObjectMetadataRequest request, CancellationToken token) => Task.FromResult(GetObjectMetadata(objects, request)));

				mock
					.Setup(client => client.ListObjectsV2Async(It.IsAny<ListObjectsV2Request>(), It.IsAny<CancellationToken>()))
					.Returns((ListObjectsV2Request request, CancellationToken token) => Task.FromResult(ListObjectsV2(objects, request)));

				return mock.Object;
			}
		#endregion

		#region private static methods
			private static PutObjectResponse PutObject(Dictionary<string, byte[]> objects, PutObjectRequest request)
			{
				using (MemoryStream buffer = new MemoryStream())
				{
					request.InputStream.CopyTo(buffer);
					objects[request.Key] = buffer.ToArray();
				}

				return new PutObjectResponse();
			}

			private static GetObjectResponse GetObject(Dictionary<string, byte[]> objects, GetObjectRequest request)
			{
				if (!objects.TryGetValue(request.Key, out byte[]? data))
					throw NotFound(request.Key);

				byte[] rangeBytes = data;
				if (request.ByteRange != null)
				{
					long start = request.ByteRange.Start;
					long end = Math.Min(request.ByteRange.End, data.Length - 1);
					int length = (int)(end - start + 1);
					rangeBytes = new byte[length];
					Array.Copy(data, start, rangeBytes, 0, length);
				}

				return new GetObjectResponse
				{
					ResponseStream = new MemoryStream(rangeBytes)
				};
			}

			private static GetObjectMetadataResponse GetObjectMetadata(Dictionary<string, byte[]> objects, GetObjectMetadataRequest request)
			{
				if (!objects.TryGetValue(request.Key, out byte[]? data))
					throw NotFound(request.Key);

				return new GetObjectMetadataResponse
				{
					ContentLength = data.Length
				};
			}

			private static ListObjectsV2Response ListObjectsV2(Dictionary<string, byte[]> objects, ListObjectsV2Request request)
			{
				List<S3Object> matches = objects.Keys
					.Where(key => string.IsNullOrEmpty(request.Prefix) || key.StartsWith(request.Prefix, StringComparison.Ordinal))
					.Select(key => new S3Object { Key = key })
					.ToList();

				return new ListObjectsV2Response
				{
					S3Objects = matches,
					IsTruncated = false
				};
			}

			private static AmazonS3Exception NotFound(string key)
			{
				return new AmazonS3Exception($"The specified key does not exist: {key}")
				{
					StatusCode = HttpStatusCode.NotFound
				};
			}
		#endregion
	}
}
