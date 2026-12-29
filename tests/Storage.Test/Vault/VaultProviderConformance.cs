using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	internal static class VaultProviderConformance
	{
		#region functions
		public static void AssertRoundTripExactBits(VaultConformanceHarness harness)
		{
			int[] lengths = new int[] { 0, 1, 7, 8, 9, 15, 16, 17 };
			Vault vault = harness.Vault;

			for (int i = 0; i < lengths.Length; ++i)
			{
				Code original = CreateDeterministicCode(lengths[i], trailingZeros: false);
				AssertRoundTrip(vault, original);

				if (lengths[i] > 0)
				{
					Code trailingZeros = CreateDeterministicCode(lengths[i], trailingZeros: true);
					AssertRoundTrip(vault, trailingZeros);
				}
			}
		}

		public static void AssertMissingRetrieveWritesNoBits(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code missing = new Code("1110001");
			Multihash id = VaultTestCodes.IdentityOf(missing);

			MemoryStream destinationStream = new MemoryStream();
			StreamBitWriter destination = new StreamBitWriter(destinationStream, leaveOpen: true);
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id, destination);
				}
			);
			Assert.Equal(0, destination.Position);
			destination.Dispose();
			Assert.Empty(destinationStream.ToArray());
		}

		public static void AssertWrongExpectedIdentityDoesNotPublish(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code original = new Code("1011001");
			Code other = new Code("0001110");
			Multihash originalId = vault.Deposit(original);

			Assert.Throws<VaultIntegrityException>(
				delegate()
				{
					vault.Deposit(other, originalId);
				}
			);

			Assert.Equal(original, vault.Retrieve(originalId));
			Assert.False(vault.Exists(VaultTestCodes.IdentityOf(other)));
		}

		public static void AssertInterruptedDuplicateLeavesOriginal(VaultConformanceHarness harness)
		{
			VaultTestHook hook = new VaultTestHook();
			Vault vault = harness.CreateVault(hook);
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			hook.FailAt(
				VaultFaultPoint.DepositAfterValidation,
				new VaultTransferException("Injected duplicate interrupt.")
			);

			Assert.Throws<VaultTransferException>(
				delegate()
				{
					vault.Deposit(original, id);
				}
			);

			Assert.Equal(original, vault.Retrieve(id));
			Assert.True(vault.Verify(id));
		}

		public static void AssertPausedDepositIsInvisible(VaultConformanceHarness harness, VaultFaultPoint point)
		{
			VaultTestHook hook = new VaultTestHook();
			hook.PauseAt(point);
			Vault vault = harness.CreateVault(hook);
			Code code = new Code("1011001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(point);

			Assert.False(vault.Exists(id));
			Assert.False(vault.Destroy(id));
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);

			List<Multihash> listed = new List<Multihash>();
			foreach (Multihash listedId in vault.Enumerate())
				listed.Add(listedId);
			Assert.DoesNotContain(id, listed);

			hook.Release(point);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
		}

		public static void AssertConcurrentIdenticalDepositsShareOneMember(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code code = new Code("11001100");
			Multihash expected = VaultTestCodes.IdentityOf(code);
			Multihash? first = null;
			Multihash? second = null;
			Exception? firstError = null;
			Exception? secondError = null;

			Thread firstThread = new Thread(
				delegate()
				{
					try
					{
						first = vault.Deposit(code);
					}
					catch (Exception exception)
					{
						firstError = exception;
					}
				}
			);
			Thread secondThread = new Thread(
				delegate()
				{
					try
					{
						second = vault.Deposit(code);
					}
					catch (Exception exception)
					{
						secondError = exception;
					}
				}
			);
			firstThread.Start();
			secondThread.Start();
			firstThread.Join();
			secondThread.Join();

			Assert.Null(firstError);
			Assert.Null(secondError);
			Assert.Equal(expected, first);
			Assert.Equal(expected, second);
			Assert.Equal(code, vault.Retrieve(expected));

			int count = 0;
			foreach (Multihash id in vault.Enumerate())
			{
				Assert.Equal(expected, id);
				count++;
			}

			Assert.Equal(1, count);
		}

		public static void AssertConcurrentIndependentDeposits(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code firstCode = new Code("10101010");
			Code secondCode = new Code("01010101");
			Multihash firstId = VaultTestCodes.IdentityOf(firstCode);
			Multihash secondId = VaultTestCodes.IdentityOf(secondCode);
			Exception? firstError = null;
			Exception? secondError = null;

			Thread firstThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(firstCode);
					}
					catch (Exception exception)
					{
						firstError = exception;
					}
				}
			);
			Thread secondThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(secondCode);
					}
					catch (Exception exception)
					{
						secondError = exception;
					}
				}
			);
			firstThread.Start();
			secondThread.Start();
			firstThread.Join();
			secondThread.Join();

			Assert.Null(firstError);
			Assert.Null(secondError);
			Assert.Equal(firstCode, vault.Retrieve(firstId));
			Assert.Equal(secondCode, vault.Retrieve(secondId));
		}

		public static void AssertPublicationVisibleBeforeReply(VaultConformanceHarness harness)
		{
			VaultTestHook hook = new VaultTestHook();
			hook.PauseAt(VaultFaultPoint.DepositAfterPublication);
			Vault vault = harness.CreateVault(hook);
			Code code = new Code("00011101");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterPublication);

			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
			Assert.True(vault.Verify(id));

			hook.Release(VaultFaultPoint.DepositAfterPublication);
			depositThread.Join();
			Assert.Null(depositError);
		}

		public static void AssertDepositDestroyOrdersAndBoolean(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code code = new Code("1110001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Assert.False(vault.Destroy(id));
			Multihash deposited = vault.Deposit(code);
			Assert.Equal(id, deposited);
			Assert.True(vault.Exists(id));

			Assert.True(vault.Destroy(id));
			Assert.False(vault.Exists(id));
			Assert.False(vault.Destroy(id));

			Multihash again = vault.Deposit(code);
			Assert.Equal(id, again);
			Assert.True(vault.Exists(id));
		}

		public static void AssertTwoDestroysYieldOneTrue(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code code = new Code("10101");
			Multihash id = vault.Deposit(code);

			bool first = false;
			bool second = false;
			Thread firstThread = new Thread(
				delegate()
				{
					first = vault.Destroy(id);
				}
			);
			Thread secondThread = new Thread(
				delegate()
				{
					second = vault.Destroy(id);
				}
			);
			firstThread.Start();
			secondThread.Start();
			firstThread.Join();
			secondThread.Join();

			Assert.True(first ^ second);
			Assert.False(vault.Exists(id));
		}

		public static void AssertForcedDepositDestroyOrders(VaultConformanceHarness harness)
		{
			VaultTestHook depositFirstHook = new VaultTestHook();
			depositFirstHook.PauseAt(VaultFaultPoint.DepositAfterPublication);
			Vault depositFirstVault = harness.CreateVault(depositFirstHook);
			Code code = new Code("11001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						depositFirstVault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			depositFirstHook.WaitUntilReached(VaultFaultPoint.DepositAfterPublication);
			Assert.True(depositFirstVault.Destroy(id));
			depositFirstHook.Release(VaultFaultPoint.DepositAfterPublication);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.False(depositFirstVault.Exists(id));
		}

		public static void AssertRetrieveAdmittedBeforeDestroyCanFinish(VaultConformanceHarness harness)
		{
			VaultTestHook hook = new VaultTestHook();
			Vault vault = harness.CreateVault(hook);
			Code code = new Code("1011001110001");
			Multihash id = vault.Deposit(code);
			hook.PauseAt(VaultFaultPoint.RetrieveAfterAdmission);

			Code? retrieved = null;
			Exception? retrieveError = null;
			Thread retrieveThread = new Thread(
				delegate()
				{
					try
					{
						retrieved = vault.Retrieve(id);
					}
					catch (Exception exception)
					{
						retrieveError = exception;
					}
				}
			);
			retrieveThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.RetrieveAfterAdmission);

			Assert.True(vault.Destroy(id));
			Assert.False(vault.Exists(id));

			hook.Release(VaultFaultPoint.RetrieveAfterAdmission);
			retrieveThread.Join();

			if (retrieveError == null)
			{
				Assert.Equal(code, retrieved);
			}
			else
			{
				Assert.True(
					retrieveError is VaultTransferException
					|| retrieveError is VaultNotFoundException
					|| retrieveError is VaultIntegrityException
					|| retrieveError is VaultUnavailableException
				);
			}

			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);
		}

		public static void AssertInterruptedDestinationDoesNotSucceed(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code code = new Code("1011001110001");
			Multihash id = vault.Deposit(code);

			FailingBitDestination destination = new FailingBitDestination();
			Assert.Throws<VaultTransferException>(
				delegate()
				{
					vault.Retrieve(id, destination);
				}
			);
			Assert.Equal(0, destination.BitsWritten);
			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
		}

		public static void AssertDamagedContentIsNotVerified(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			byte[] damaged = VaultBitTransfer.PackCode(original);
			damaged[0] ^= 0x01;
			harness.DamageStoredContent(id, damaged, original.Length);

			Assert.True(vault.Exists(id));
			Assert.False(vault.Verify(id));
		}

		public static void AssertCorruptDuplicateLeavesDamagedEntry(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			byte[] damaged = new byte[] { 0x00 };
			harness.DamageStoredContent(id, damaged, original.Length);

			Assert.Throws<VaultIntegrityException>(
				delegate()
				{
					vault.Deposit(original, id);
				}
			);
			Assert.True(vault.Exists(id));
			Assert.False(vault.Verify(id));
		}

		public static void AssertUnavailableIsDistinct(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			Code code = new Code("1010");
			Multihash id = vault.Deposit(code);
			harness.SetUnavailable(true);

			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Exists(id);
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
					vault.Destroy(id);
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
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Verify(id);
				}
			);
		}

		public static void AssertEnumerateOmitsStagingAndReportsContinuousMembers(VaultConformanceHarness harness)
		{
			VaultTestHook hook = new VaultTestHook();
			Vault vault = harness.CreateVault(hook);

			Code published = new Code("111");
			Multihash publishedId = vault.Deposit(published);
			hook.PauseAt(VaultFaultPoint.DepositAfterValidation);

			Code staging = new Code("000111");
			Multihash stagingId = VaultTestCodes.IdentityOf(staging);
			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(staging);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterValidation);

			Assert.True(vault.Exists(publishedId));
			Assert.False(vault.Exists(stagingId));

			List<Multihash> listed = new List<Multihash>();
			foreach (Multihash id in vault.Enumerate())
				listed.Add(id);

			Assert.Single(listed);
			Assert.Equal(publishedId, listed[0]);

			hook.Release(VaultFaultPoint.DepositAfterValidation);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.True(vault.Exists(stagingId));

			Code later = new Code("1010");
			Multihash laterId = vault.Deposit(later);
			List<Multihash> secondPass = new List<Multihash>();
			foreach (Multihash id in vault.Enumerate())
				secondPass.Add(id);

			Assert.Contains(publishedId, secondPass);
			Assert.Contains(stagingId, secondPass);
			Assert.Contains(laterId, secondPass);
		}

		public static void AssertBoundedStreamingBeyondChunkBuffer(VaultConformanceHarness harness)
		{
			Vault vault = harness.Vault;
			long bitLength = VaultBitTransfer.ChunkBitCount * 3 + 17;
			CountingBitSource source = new CountingBitSource(bitLength);
			Multihash id = vault.Deposit(source, bitLength);
			Assert.True(source.MaxRequestedBitCount <= VaultBitTransfer.ChunkBitCount);
			Assert.True(vault.Exists(id));

			CountingBitDestination destination = new CountingBitDestination();
			vault.Retrieve(id, destination);
			Assert.Equal(bitLength, destination.BitsWritten);
			Assert.True(destination.MaxWrittenBitCount <= VaultBitTransfer.ChunkBitCount);
			Assert.True(vault.Verify(id));
		}

		private static void AssertRoundTrip(Vault vault, Code original)
		{
			Multihash id = vault.Deposit(original);
			Assert.Equal(VaultTestCodes.IdentityOf(original), id);
			Assert.True(vault.Exists(id));

			Code retrieved = vault.Retrieve(id);
			Assert.Equal(original, retrieved);
			Assert.Equal(original.Length, retrieved.Length);
			Assert.True(vault.Verify(id));

			MemoryStream destinationStream = new MemoryStream();
			StreamBitWriter destination = new StreamBitWriter(destinationStream, leaveOpen: true);
			vault.Retrieve(id, destination);
			Assert.Equal(original.Length, destination.Position);
			destination.Dispose();

			Code streamed = VaultBitTransfer.ToCode(destinationStream.ToArray(), original.Length);
			Assert.Equal(original, streamed);
		}

		private static Code CreateDeterministicCode(int length, bool trailingZeros)
		{
			if (length == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(length);
			for (int i = 0; i < length; ++i)
			{
				if (trailingZeros)
					builder[i] = i == 0 ? 1 : 0;
				else if ((i % 2) == 0)
					builder[i] = 1;
			}

			return builder.Build();
		}
		#endregion

		#region nested types
		private sealed class FailingBitDestination : BitStream
		{
			#region fields
			private int _bitsWritten;
			#endregion

			#region constructors
			public FailingBitDestination()
			{
				_bitsWritten = 0;
			}
			#endregion

			#region properties
			public int BitsWritten
			{
				get
				{
					return _bitsWritten;
				}
			}
			#endregion

			#region BitStream properties
			public override bool CanRead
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
					return !IsDisposed;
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
				return new Code(0);
			}

			public override void WriteBits(Code code)
			{
				PrepareWrite(code);
				throw new IOException("Injected destination failure.");
			}

			public override void AlignToNextByteBoundary()
			{
				PrepareOperation();
				throw new NotSupportedException();
			}
			#endregion
		}

		private sealed class CountingBitSource : BitStream
		{
			#region fields
			private readonly long _bitLength;
			private long _bitsRead;
			private int _maxRequestedBitCount;
			#endregion

			#region constructors
			public CountingBitSource(long bitLength)
			{
				_bitLength = bitLength;
				_bitsRead = 0;
				_maxRequestedBitCount = 0;
			}
			#endregion

			#region properties
			public int MaxRequestedBitCount
			{
				get
				{
					return _maxRequestedBitCount;
				}
			}
			#endregion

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
				if (bitCount > _maxRequestedBitCount)
					_maxRequestedBitCount = bitCount;

				if (_bitsRead + bitCount > _bitLength)
					throw new EndOfStreamException();

				CodeBuilder builder = new CodeBuilder(bitCount);
				for (int i = 0; i < bitCount; ++i)
				{
					long absolute = _bitsRead + i;
					builder[i] = (absolute % 2) == 0 ? 1 : 0;
				}

				_bitsRead += bitCount;
				AdvancePosition(bitCount);
				return builder.Build();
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

		private sealed class CountingBitDestination : BitStream
		{
			#region fields
			private long _bitsWritten;
			private int _maxWrittenBitCount;
			#endregion

			#region properties
			public long BitsWritten
			{
				get
				{
					return _bitsWritten;
				}
			}

			public int MaxWrittenBitCount
			{
				get
				{
					return _maxWrittenBitCount;
				}
			}
			#endregion

			#region BitStream properties
			public override bool CanRead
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
					return !IsDisposed;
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
				return new Code(0);
			}

			public override void WriteBits(Code code)
			{
				PrepareWrite(code);
				if (code.Length > _maxWrittenBitCount)
					_maxWrittenBitCount = code.Length;
				_bitsWritten += code.Length;
				AdvancePosition(code.Length);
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
