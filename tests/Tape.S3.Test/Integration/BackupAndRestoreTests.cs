using Amazon.S3;
using BigRedProf.Data.Core;
using BigRedProf.Data.Tape.Libraries;
using BigRedProf.Data.Tape.S3.Test._TestHelpers;
using System.Collections.Generic;
using System.Linq;

namespace BigRedProf.Data.Tape.S3.Test.Integration
{
	/// <summary>
	/// Exercises the real backup/restore flow (<see cref="BackupWizard"/>/<see cref="RestorationWizard"/>)
	/// against <see cref="S3Library"/>/<see cref="Providers.S3.S3TapeProvider"/>, reopening a fresh
	/// provider/library instance over the same backing <see cref="FakeS3Client"/> objects before
	/// restoring. That reopen is the point: it stands in for a new process attaching to the same
	/// bucket, so any state the provider kept only in memory (instead of persisting to S3) would
	/// show up as missing content or labels here.
	/// </summary>
	public class BackupAndRestoreTests
	{
		#region fields
			private const string BucketName = "integration-test-bucket";
			private const string KeyPrefix = "tapes/";
		#endregion

		#region integration tests
			[Trait("Region", "Backup And Restore")]
			[Fact]
			public void BackupAndRestore_ShouldRoundTripBytesAndLabels_ThroughAReopenedS3Provider()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				Guid seriesId = new Guid("eeeeeeee-0000-0000-0000-000000000001");
				string seriesName = "S3 Backup Series";
				string seriesDescription = "Round-trips bytes and labels through a reopened S3 provider.";
				Code checkpoint = new Code("11000011");

				S3Library writingLibrary = CreateLibrary(objects);
				BackupWizard backupWizard = BackupWizard.CreateNew(writingLibrary, seriesId, seriesName, seriesDescription);
				backupWizard.Writer.WriteBits("00000000");
				backupWizard.Writer.WriteBits("11111111");
				backupWizard.Writer.WriteBits("10101010");
				backupWizard.Writer.WriteBits("01010101");
				backupWizard.SetLatestCheckpoint(checkpoint);

				S3Library reopenedLibrary = CreateLibrary(objects);
				RestorationWizard restorationWizard = RestorationWizard.OpenExistingTapeSeries(reopenedLibrary, seriesId, 0);
				Assert.Equal("00000000", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("11111111", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("10101010", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("01010101", restorationWizard.Reader.ReadBits(8));

				Tape tape = reopenedLibrary.Librarian.FetchTapesInSeries(seriesId).Single();
				TapeLabel label = tape.ReadLabel();
				Assert.Equal(seriesId, label.SeriesId);
				Assert.Equal(seriesName, label.SeriesName);
				string? restoredSeriesDescription;
				Assert.True(label.TryGetSeriesDescription(out restoredSeriesDescription));
				Assert.Equal(seriesDescription, restoredSeriesDescription);
				Code? restoredCheckpoint;
				Assert.True(label.TryGetClientCheckpoint(out restoredCheckpoint));
				Assert.Equal(checkpoint, restoredCheckpoint);
			}

			[Trait("Region", "Backup And Restore")]
			[Fact]
			public void BackupAndRestore_ShouldSupportIncrementalAppends_ThroughAReopenedS3Provider()
			{
				Dictionary<string, byte[]> objects = new Dictionary<string, byte[]>();
				Guid seriesId = new Guid("eeeeeeee-0000-0000-0000-000000000002");
				string seriesName = "S3 Incremental Series";
				Code firstCheckpoint = new Code("0001");
				Code secondCheckpoint = new Code("1110");

				S3Library firstSessionLibrary = CreateLibrary(objects);
				BackupWizard firstSessionWizard = BackupWizard.CreateNew(firstSessionLibrary, seriesId, seriesName, "First incremental chunk.");
				firstSessionWizard.Writer.WriteBits("00000000");
				firstSessionWizard.Writer.WriteBits("11111111");
				firstSessionWizard.SetLatestCheckpoint(firstCheckpoint);

				S3Library secondSessionLibrary = CreateLibrary(objects);
				BackupWizard secondSessionWizard = BackupWizard.OpenExisting(secondSessionLibrary, seriesId);
				Assert.Equal(firstCheckpoint, secondSessionWizard.GetLatestCheckpoint());
				secondSessionWizard.Writer.WriteBits("10101010");
				secondSessionWizard.Writer.WriteBits("01010101");
				secondSessionWizard.SetLatestCheckpoint(secondCheckpoint);

				S3Library restoringLibrary = CreateLibrary(objects);
				RestorationWizard restorationWizard = RestorationWizard.OpenExistingTapeSeries(restoringLibrary, seriesId, 0);
				Assert.Equal("00000000", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("11111111", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("10101010", restorationWizard.Reader.ReadBits(8));
				Assert.Equal("01010101", restorationWizard.Reader.ReadBits(8));

				Tape tape = restoringLibrary.Librarian.FetchTapesInSeries(seriesId).Single();
				TapeLabel label = tape.ReadLabel();
				Code? restoredCheckpoint;
				Assert.True(label.TryGetClientCheckpoint(out restoredCheckpoint));
				Assert.Equal(secondCheckpoint, restoredCheckpoint);
			}
		#endregion

		#region private methods
			private static S3Library CreateLibrary(Dictionary<string, byte[]> objects)
			{
				IAmazonS3 s3Client = FakeS3Client.Create(objects);
				return new S3Library(s3Client, BucketName, KeyPrefix);
			}
		#endregion
	}
}
