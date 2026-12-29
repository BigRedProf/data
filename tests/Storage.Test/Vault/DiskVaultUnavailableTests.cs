using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.IO;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class DiskVaultUnavailableTests
	{
		#region inaccessible storage
		[Fact]
		public void CommittedDirectoryReplacedByFile_OperationsThrowUnavailable()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("1011001");
				Multihash id = vault.Deposit(code);
				string committedRoot = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.CommittedDirectoryName
				);
				string backupRoot = committedRoot + "-backup";

				try
				{
					Directory.Move(committedRoot, backupRoot);
					File.WriteAllText(committedRoot, "not-a-directory");

					AssertUnavailable(vault, id, code);
				}
				finally
				{
					RestoreDirectory(committedRoot, backupRoot);
				}

				Assert.True(vault.Exists(id));
				Assert.Equal(code, vault.Retrieve(id));
			}
		}

		[Fact]
		public void PendingRemovalDirectoryReplacedByFile_OperationsThrowUnavailable()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("0001110");
				Multihash id = vault.Deposit(code);
				string pendingRoot = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.PendingRemovalDirectoryName
				);
				string backupRoot = pendingRoot + "-backup";

				try
				{
					Directory.Move(pendingRoot, backupRoot);
					File.WriteAllText(pendingRoot, "not-a-directory");

					AssertUnavailable(vault, id, code);
				}
				finally
				{
					RestoreDirectory(pendingRoot, backupRoot);
				}

				Assert.True(vault.Exists(id));
				Assert.Equal(code, vault.Retrieve(id));
			}
		}

		[Fact]
		public void MissingCommittedDirectoryAfterOpen_IsUnavailableRatherThanAbsent()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("1110001");
				Multihash id = vault.Deposit(code);
				string committedRoot = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.CommittedDirectoryName
				);
				string backupRoot = committedRoot + "-backup";

				try
				{
					Directory.Move(committedRoot, backupRoot);
					AssertUnavailable(vault, id, code);
				}
				finally
				{
					RestoreDirectory(committedRoot, backupRoot);
				}

				Assert.True(vault.Exists(id));
			}
		}

		[Fact]
		public void CommittedDirectoryWithoutTraversalPermission_ThrowsUnavailableWhenEnforced()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("10101");
				Multihash id = vault.Deposit(code);
				string committedRoot = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.CommittedDirectoryName
				);

				if (!TryDenyDirectoryAccess(committedRoot))
					return;

				try
				{
					AssertUnavailable(vault, id, code);
				}
				finally
				{
					RestoreDirectoryAccess(committedRoot);
				}

				Assert.True(vault.Exists(id));
				Assert.Equal(code, vault.Retrieve(id));
			}
		}

		[Fact]
		public void FailingStagingWrite_ThrowsUnavailable_NotTransfer()
		{
			MemoryStream sourceStream = new MemoryStream();
			Code code = new Code("10110011");
			StreamBitReader source = VaultTestCodes.OpenReader(code, sourceStream);
			FailingWriteStream destination = new FailingWriteStream();

			IOException writeError = Assert.Throws<IOException>(
				delegate()
				{
					VaultBitTransfer.CopySourceToPackedStream(source, code.Length, destination, null);
				}
			);
			Assert.Equal("Injected staging write failure.", writeError.Message);
			source.Dispose();

			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				string stagingRoot = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.StagingDirectoryName
				);

				if (!TryDenyDirectoryWrite(stagingRoot))
					return;

				try
				{
					Assert.Throws<VaultUnavailableException>(
						delegate()
						{
							vault.Deposit(code);
						}
					);
				}
				finally
				{
					RestoreDirectoryAccess(stagingRoot);
				}
			}
		}

		[Fact]
		public void FailingSourceBitStream_ThrowsTransfer()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				FailingReadBitSource source = new FailingReadBitSource();
				Assert.Throws<VaultTransferException>(
					delegate()
					{
						vault.Deposit(source, 8);
					}
				);
				Assert.Empty(vault.Enumerate());
			}
		}

		[Fact]
		public void MissingCode_StillReportsAbsence_WhenStorageIsAccessible()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code missing = new Code("11001");
				Multihash id = VaultTestCodes.IdentityOf(missing);

				Assert.False(vault.Exists(id));
				Assert.False(vault.Destroy(id));
				Assert.Throws<VaultNotFoundException>(
					delegate()
					{
						vault.Retrieve(id);
					}
				);
			}
		}
		#endregion

		#region helpers
		private static void AssertUnavailable(Vault vault, Multihash id, Code code)
		{
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Exists(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Destroy(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Deposit(code);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					foreach (Multihash ignored in vault.Enumerate())
					{
					}
				}
			);
		}

		private static void RestoreDirectory(string directoryPath, string backupPath)
		{
			if (File.Exists(directoryPath))
				File.Delete(directoryPath);

			if (Directory.Exists(directoryPath))
				return;

			if (Directory.Exists(backupPath))
				Directory.Move(backupPath, directoryPath);
		}

		private static bool TryDenyDirectoryAccess(string directoryPath)
		{
			if (OperatingSystem.IsWindows())
				return false;

			File.SetUnixFileMode(directoryPath, UnixFileMode.None);
			try
			{
				Directory.GetFileSystemEntries(directoryPath);
				RestoreDirectoryAccess(directoryPath);
				return false;
			}
			catch (UnauthorizedAccessException)
			{
				return true;
			}
			catch (IOException)
			{
				return true;
			}
		}

		private static bool TryDenyDirectoryWrite(string directoryPath)
		{
			if (OperatingSystem.IsWindows())
				return false;

			File.SetUnixFileMode(
				directoryPath,
				UnixFileMode.UserRead | UnixFileMode.UserExecute
			);
			string probePath = Path.Combine(directoryPath, "write-probe");
			try
			{
				File.WriteAllText(probePath, "probe");
				File.Delete(probePath);
				RestoreDirectoryAccess(directoryPath);
				return false;
			}
			catch (UnauthorizedAccessException)
			{
				return true;
			}
			catch (IOException)
			{
				return true;
			}
		}

		private static void RestoreDirectoryAccess(string directoryPath)
		{
			if (OperatingSystem.IsWindows())
				return;

			if (!Directory.Exists(directoryPath))
				return;

			File.SetUnixFileMode(
				directoryPath,
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
			);
		}
		#endregion

		#region nested types
		private sealed class FailingWriteStream : Stream
		{
			#region properties
			public override bool CanRead
			{
				get
				{
					return false;
				}
			}

			public override bool CanSeek
			{
				get
				{
					return false;
				}
			}

			public override bool CanWrite
			{
				get
				{
					return true;
				}
			}

			public override long Length
			{
				get
				{
					throw new NotSupportedException();
				}
			}

			public override long Position
			{
				get
				{
					throw new NotSupportedException();
				}
				set
				{
					throw new NotSupportedException();
				}
			}
			#endregion

			#region methods
			public override void Flush()
			{
			}

			public override int Read(byte[] buffer, int offset, int count)
			{
				throw new NotSupportedException();
			}

			public override long Seek(long offset, SeekOrigin origin)
			{
				throw new NotSupportedException();
			}

			public override void SetLength(long value)
			{
				throw new NotSupportedException();
			}

			public override void Write(byte[] buffer, int offset, int count)
			{
				throw new IOException("Injected staging write failure.");
			}
			#endregion
		}

		private sealed class FailingReadBitSource : BitStream
		{
			#region BitStream properties
			public override bool CanRead
			{
				get
				{
					return !IsDisposed;
				}
			}

			public override bool CanWrite
			{
				get
				{
					return false;
				}
			}

			public override bool CanSeek
			{
				get
				{
					return false;
				}
			}
			#endregion

			#region BitStream methods
			public override Code ReadBits(int bitCount)
			{
				PrepareRead(bitCount);
				throw new IOException("Injected source read failure.");
			}

			public override void WriteBits(Code code)
			{
				PrepareWrite(code);
			}

			public override void AlignToNextByteBoundary()
			{
				PrepareOperation();
				throw new NotSupportedException();
			}
			#endregion
		}
		#endregion
	}
}
