using Amazon.S3;
using BigRedProf.Data.Core;
using BigRedProf.Data.Tape.Providers.S3;
using System;

namespace BigRedProf.Data.Tape.Libraries
{
	public sealed class S3Library : TapeLibrary
	{
		#region constructors
			public S3Library(string bucketName)
				: this((IPiedPiper?)null, bucketName, null)
			{
			}

			public S3Library(string bucketName, string? keyPrefix)
				: this((IPiedPiper?)null, bucketName, keyPrefix)
			{
			}

			public S3Library(IPiedPiper? piedPiper, string bucketName, string? keyPrefix)
				: base(CreateLibrarian(piedPiper, bucketName, keyPrefix))
			{
			}

			public S3Library(IAmazonS3 s3Client, string bucketName)
				: this((IPiedPiper?)null, s3Client, bucketName, null)
			{
			}

			public S3Library(IAmazonS3 s3Client, string bucketName, string? keyPrefix)
				: this((IPiedPiper?)null, s3Client, bucketName, keyPrefix)
			{
			}

			public S3Library(IPiedPiper? piedPiper, IAmazonS3 s3Client, string bucketName, string? keyPrefix)
				: base(CreateLibrarian(piedPiper, s3Client, bucketName, keyPrefix))
			{
			}
		#endregion

		#region private static methods
			private static Librarian CreateLibrarian(IPiedPiper? piedPiper, string bucketName, string? keyPrefix)
			{
				if (string.IsNullOrWhiteSpace(bucketName))
					throw new ArgumentException("Bucket name cannot be null or whitespace.", nameof(bucketName));

				IPiedPiper actualPiedPiper = PreparePiedPiper(piedPiper);
				S3TapeProvider provider = new S3TapeProvider(actualPiedPiper, bucketName, keyPrefix);
				return new Librarian(provider);
			}

			private static Librarian CreateLibrarian(IPiedPiper? piedPiper, IAmazonS3 s3Client, string bucketName, string? keyPrefix)
			{
				if (s3Client == null)
					throw new ArgumentNullException(nameof(s3Client));

				if (string.IsNullOrWhiteSpace(bucketName))
					throw new ArgumentException("Bucket name cannot be null or whitespace.", nameof(bucketName));

				IPiedPiper actualPiedPiper = PreparePiedPiper(piedPiper);
				S3TapeProvider provider = new S3TapeProvider(actualPiedPiper, s3Client, bucketName, keyPrefix);
				return new Librarian(provider);
			}
		#endregion
	}
}
