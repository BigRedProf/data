using Amazon.S3;
using BigRedProf.Data.Tape.Providers.S3;
using BigRedProf.Data.Tape.S3.Test._TestHelpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BigRedProf.Data.Tape.S3.Test.Providers.S3
{
	public class S3TapeProviderTests
	{
		#region fields
			private static readonly Guid FirstTapeId = new Guid("00000000-0000-0000-0000-000000000001");
			private static readonly Guid SecondTapeId = new Guid("00000000-0000-0000-0000-000000000002");
			private const string BucketName = "test-bucket";
			private const string KeyPrefix = "tapes/";
		#endregion

		#region S3TapeProvider methods
			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void CreateNew_ShouldStoreContentAndLabelObjectsUnderTheExpectedKeys()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);

				Tape.CreateNew(provider, FirstTapeId);

				Assert.True(objects.ContainsKey($"{KeyPrefix}{FirstTapeId:D}.tape"));
				Assert.True(objects.ContainsKey($"{KeyPrefix}labels/{FirstTapeId:D}.label"));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void TryFetchTapeInternal_ForATapeNeverCreated_ShouldReturnFalse()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);

				bool found = provider.TryFetchTapeInternal(FirstTapeId, out Tape? tape);

				Assert.False(found);
				Assert.Null(tape);
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void TryFetchTapeInternal_ForAnExistingTape_ShouldReturnTrue()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);

				bool found = provider.TryFetchTapeInternal(FirstTapeId, out Tape? tape);

				Assert.True(found);
				Assert.NotNull(tape);
				Assert.Equal(FirstTapeId, tape!.Id);
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void WriteThenRead_AtAnOffset_ShouldRoundTrip()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);
				byte[] content = new byte[] { 0x0A, 0x0B, 0x0C };

				provider.WriteTapeInternal(FirstTapeId, content, 100, content.Length);

				Assert.Equal(content, provider.ReadTapeInternal(FirstTapeId, 100, content.Length));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void Read_PastTheEndOfWhatWasWritten_ShouldReturnWrittenBytesThenZeros()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);
				byte[] content = new byte[] { 0x11, 0x22, 0x33, 0x44 };
				provider.WriteTapeInternal(FirstTapeId, content, 0, content.Length);

				byte[] expected = new byte[] { 0x11, 0x22, 0x33, 0x44, 0x00, 0x00 };
				Assert.Equal(expected, provider.ReadTapeInternal(FirstTapeId, 0, 6));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void WriteTapeInternal_AcrossTwoNonOverlappingWrites_ShouldPreserveBoth()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);

				provider.WriteTapeInternal(FirstTapeId, new byte[] { 0xAA, 0xBB }, 0, 2);
				provider.WriteTapeInternal(FirstTapeId, new byte[] { 0xCC, 0xDD }, 10, 2);

				Assert.Equal(new byte[] { 0xAA, 0xBB }, provider.ReadTapeInternal(FirstTapeId, 0, 2));
				Assert.Equal(new byte[] { 0xCC, 0xDD }, provider.ReadTapeInternal(FirstTapeId, 10, 2));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void WriteLabelThenReadLabel_ShouldRoundTrip()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);
				byte[] label = new byte[] { 0x01, 0x02, 0x03, 0x04 };

				provider.WriteLabelInternal(FirstTapeId, label);

				Assert.Equal(label, provider.ReadLabelInternal(FirstTapeId));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void FetchAllTapesInternal_ShouldEnumerateEveryCreatedTapeAndNothingElse()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider provider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(provider, FirstTapeId);
				Tape.CreateNew(provider, SecondTapeId);

				List<Guid> tapeIds = provider.FetchAllTapesInternal().Select(tape => tape.Id).ToList();

				Assert.Equal(2, tapeIds.Count);
				Assert.Contains(FirstTapeId, tapeIds);
				Assert.Contains(SecondTapeId, tapeIds);
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void Reopen_AgainstTheSameBackingObjects_ShouldSeePriorTapesAndContent()
			{
				// A fresh S3TapeProvider instance, pointed at the same bucket/prefix, stands in
				// for a new process reopening the library: there is no provider-side state to
				// carry over, only the objects already in S3.
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				TapeProvider firstSessionProvider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);
				Tape.CreateNew(firstSessionProvider, FirstTapeId);
				firstSessionProvider.WriteTapeInternal(FirstTapeId, new byte[] { 0xEE, 0xFF }, 0, 2);

				TapeProvider reopenedProvider = new S3TapeProvider(s3Client, BucketName, KeyPrefix);

				bool found = reopenedProvider.TryFetchTapeInternal(FirstTapeId, out Tape? tape);
				Assert.True(found);
				Assert.NotNull(tape);
				Assert.Equal(new byte[] { 0xEE, 0xFF }, reopenedProvider.ReadTapeInternal(FirstTapeId, 0, 2));
				Assert.Equal(FirstTapeId, reopenedProvider.FetchAllTapesInternal().Single().Id);
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void Constructor_WithNullBucketName_ShouldThrow()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				IAmazonS3 s3Client = FakeS3Client.Create(objects);

				Assert.Throws<ArgumentException>(() => new S3TapeProvider(s3Client, null!));
			}

			[Trait("Region", "S3TapeProvider methods")]
			[Fact]
			public void Constructor_WithNullS3Client_ShouldThrow()
			{
				Assert.Throws<ArgumentNullException>(() => new S3TapeProvider((IAmazonS3)null!, BucketName));
			}
		#endregion
	}
}
