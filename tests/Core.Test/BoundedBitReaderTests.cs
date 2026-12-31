using BigRedProf.Data.Core;
using System;
using System.IO;
using Xunit;

namespace BigRedProf.Data.Test
{
	public class BoundedBitReaderTests
	{
		#region constructors
		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldThrowWhenCodeIsNull()
		{
			Assert.Throws<ArgumentNullException>(
				delegate()
				{
					new BoundedBitReader((Code)null!);
				}
			);
		}

		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldValidateOffsetAndLength()
		{
			ReadOnlyMemory<byte> twoBytes = new ReadOnlyMemory<byte>(new byte[] { 0xAA, 0x55 });

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					new BoundedBitReader(twoBytes, -1, 0);
				}
			);

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					new BoundedBitReader(twoBytes, 0, -1);
				}
			);

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					new BoundedBitReader(twoBytes, 17, 0);
				}
			);

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					new BoundedBitReader(twoBytes, 12, 5);
				}
			);

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					new BoundedBitReader(twoBytes, 1, int.MaxValue);
				}
			);

			using (BoundedBitReader emptyAtEnd = new BoundedBitReader(twoBytes, 16, 0))
			{
				Assert.Equal(new Code(0), emptyAtEnd.ReadBits(0));
				Assert.Equal(0, emptyAtEnd.Position);
				Assert.Throws<EndOfStreamException>(
					delegate()
					{
						emptyAtEnd.ReadBits(1);
					}
				);
			}
		}
		#endregion

		#region methods
		[Fact]
		[Trait("Region", "methods")]
		public void ThirteenBitCode_ShouldRejectExtraReadAndOverrunAndInvalidAlignment()
		{
			Code code = new Code("1011001010111");

			using (BoundedBitReader reader = new BoundedBitReader(code))
			{
				Assert.Equal(code, reader.ReadBits(13));
				Assert.Equal(13, reader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.ReadBits(1);
					}
				);
				Assert.Equal(13, reader.Position);
				AssertFaulted(reader, end);
			}

			using (BoundedBitReader reader = new BoundedBitReader(code))
			{
				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.ReadBits(14);
					}
				);
				Assert.Equal(0, reader.Position);
				AssertFaulted(reader, end);
			}

			using (BoundedBitReader reader = new BoundedBitReader(code))
			{
				Assert.Equal(code, reader.ReadBits(13));
				Assert.Equal(13, reader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.AlignToNextByteBoundary();
					}
				);
				Assert.Equal(13, reader.Position);
				AssertFaulted(reader, end);
			}
		}

		[Fact]
		[Trait("Region", "methods")]
		public void ZeroLengthInputs_ShouldAllowNoOpsAndRejectReads()
		{
			using (BoundedBitReader codeReader = new BoundedBitReader(new Code(0)))
			{
				Assert.Equal(new Code(0), codeReader.ReadBits(0));
				codeReader.AlignToNextByteBoundary();
				codeReader.Flush();
				Assert.Equal(0, codeReader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						codeReader.ReadBits(1);
					}
				);
				Assert.Equal(0, codeReader.Position);
				AssertFaulted(codeReader, end);
			}

			using (BoundedBitReader emptyMemoryReader = new BoundedBitReader(ReadOnlyMemory<byte>.Empty, 0, 0))
			{
				Assert.Equal(new Code(0), emptyMemoryReader.ReadBits(0));
				emptyMemoryReader.AlignToNextByteBoundary();
				emptyMemoryReader.Flush();
				Assert.Equal(0, emptyMemoryReader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						emptyMemoryReader.ReadBits(1);
					}
				);
				Assert.Equal(0, emptyMemoryReader.Position);
				AssertFaulted(emptyMemoryReader, end);
			}
		}

		[Fact]
		[Trait("Region", "methods")]
		public void AllByteAlignedAndPartialFinalByteLengths_ShouldHonorExactLimit()
		{
			int[] lengths = new int[]
			{
				0, 1, 2, 3, 4, 5, 6, 7,
				8, 9, 10, 11, 12, 13, 14, 15,
				16, 24
			};

			foreach (int length in lengths)
			{
				Code expected = BuildDeterministicCode(length);

				// Single exact read
				using (BoundedBitReader reader = new BoundedBitReader(expected))
				{
					Assert.Equal(expected, reader.ReadBits(length));
					Assert.Equal(length, reader.Position);

					if (length % 8 == 0)
					{
						reader.AlignToNextByteBoundary();
						Assert.Equal(length, reader.Position);
					}
					else
					{
						EndOfStreamException alignEnd = Assert.Throws<EndOfStreamException>(
							delegate()
							{
								reader.AlignToNextByteBoundary();
							}
						);
						Assert.Equal(length, reader.Position);
						AssertFaulted(reader, alignEnd);
						continue;
					}

					EndOfStreamException readEnd = Assert.Throws<EndOfStreamException>(
						delegate()
						{
							reader.ReadBits(1);
						}
					);
					Assert.Equal(length, reader.Position);
					AssertFaulted(reader, readEnd);
				}

				// One bit past the end on a fresh reader
				using (BoundedBitReader reader = new BoundedBitReader(expected))
				{
					EndOfStreamException end = Assert.Throws<EndOfStreamException>(
						delegate()
						{
							reader.ReadBits(length + 1);
						}
					);
					Assert.Equal(0, reader.Position);
					AssertFaulted(reader, end);
				}

				// Exact read followed by one extra bit on a fresh reader
				using (BoundedBitReader reader = new BoundedBitReader(expected))
				{
					Assert.Equal(expected, reader.ReadBits(length));
					EndOfStreamException end = Assert.Throws<EndOfStreamException>(
						delegate()
						{
							reader.ReadBits(1);
						}
					);
					Assert.Equal(length, reader.Position);
					AssertFaulted(reader, end);
				}

				// One bit at a time (exercises both aligned and unaligned read paths)
				using (BoundedBitReader reader = new BoundedBitReader(expected))
				{
					CodeBuilder actualBuilder = new CodeBuilder(length);
					for (int i = 0; i < length; ++i)
					{
						Code bitCode = reader.ReadBits(1);
						Assert.Equal(1, bitCode.Length);
						actualBuilder[i] = bitCode[0];
					}

					Assert.Equal(expected, actualBuilder.Build());
					Assert.Equal(length, reader.Position);
				}

				// Multi-chunk reads crossing byte boundaries
				if (length >= 3)
				{
					int firstChunk = 3;
					int secondChunk = length - firstChunk;
					using (BoundedBitReader reader = new BoundedBitReader(expected))
					{
						Assert.Equal(expected[0, firstChunk], reader.ReadBits(firstChunk));
						Assert.Equal(expected[firstChunk, secondChunk], reader.ReadBits(secondChunk));
						Assert.Equal(length, reader.Position);
					}
				}
			}
		}

		[Fact]
		[Trait("Region", "methods")]
		public void ValidAlignmentWithinLimit_ShouldSucceedAndStopAtExactBoundary()
		{
			Code thirteenBits = new Code("1011001010111");
			using (BoundedBitReader reader = new BoundedBitReader(thirteenBits))
			{
				Assert.Equal<Code>("101", reader.ReadBits(3));
				Assert.Equal(3, reader.Position);

				reader.AlignToNextByteBoundary();
				Assert.Equal(8, reader.Position);

				Assert.Equal<Code>("10111", reader.ReadBits(5));
				Assert.Equal(13, reader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.ReadBits(1);
					}
				);
				Assert.Equal(13, reader.Position);
				AssertFaulted(reader, end);
			}

			Code eightBits = new Code("10110010");
			using (BoundedBitReader reader = new BoundedBitReader(eightBits))
			{
				Assert.Equal<Code>("101", reader.ReadBits(3));
				reader.AlignToNextByteBoundary();
				Assert.Equal(8, reader.Position);
				Assert.Equal(new Code(0), reader.ReadBits(0));
				reader.AlignToNextByteBoundary();
				Assert.Equal(8, reader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.ReadBits(1);
					}
				);
				Assert.Equal(8, reader.Position);
				AssertFaulted(reader, end);
			}

			using (BoundedBitReader reader = new BoundedBitReader(thirteenBits))
			{
				Assert.Equal<Code>("1011001010", reader.ReadBits(10));
				Assert.Equal(10, reader.Position);

				EndOfStreamException end = Assert.Throws<EndOfStreamException>(
					delegate()
					{
						reader.AlignToNextByteBoundary();
					}
				);
				Assert.Equal(10, reader.Position);
				AssertFaulted(reader, end);
			}
		}

		[Fact]
		[Trait("Region", "methods")]
		public void NonZeroBitOffset_ShouldReadExactSliceAndAlignRelativeToStreamPosition()
		{
			int[] offsets = new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 11 };
			Code payload = BuildDeterministicCode(13);

			foreach (int offset in offsets)
			{
				int totalBits = offset + payload.Length + 9;
				CodeBuilder backingBuilder = new CodeBuilder(totalBits);
				for (int i = 0; i < totalBits; ++i)
					backingBuilder[i] = 1;

				for (int i = 0; i < payload.Length; ++i)
					backingBuilder[offset + i] = payload[i];

				Code backingCode = backingBuilder.Build();
				ReadOnlyMemory<byte> memory = backingCode.AsMemory();

				using (BoundedBitReader reader = new BoundedBitReader(memory, offset, payload.Length))
				{
					Assert.Equal(0, reader.Position);
					Assert.Equal(payload, reader.ReadBits(payload.Length));
					Assert.Equal(payload.Length, reader.Position);

					EndOfStreamException end = Assert.Throws<EndOfStreamException>(
						delegate()
						{
							reader.ReadBits(1);
						}
					);
					Assert.Equal(payload.Length, reader.Position);
					AssertFaulted(reader, end);
				}

				// Alignment uses logical Position % 8, not (bitOffset + Position) % 8.
				using (BoundedBitReader reader = new BoundedBitReader(memory, offset, payload.Length))
				{
					Assert.Equal(payload[0, 3], reader.ReadBits(3));
					Assert.Equal(3, reader.Position);
					reader.AlignToNextByteBoundary();
					Assert.Equal(8, reader.Position);
					Assert.Equal(payload[8, 5], reader.ReadBits(5));
					Assert.Equal(13, reader.Position);
				}
			}
		}

		[Fact]
		[Trait("Region", "methods")]
		public void ExceptionPrecedenceAndLifetime_ShouldMatchBitStreamContract()
		{
			BoundedBitReader healthyReader = new BoundedBitReader(new Code("101"));
			Assert.True(healthyReader.CanRead);
			Assert.False(healthyReader.CanWrite);
			Assert.False(healthyReader.CanSeek);

			Assert.Throws<NotSupportedException>(
				delegate()
				{
					healthyReader.WriteBits(null!);
				}
			);
			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					healthyReader.ReadBits(-1);
				}
			);
			Assert.Throws<NotSupportedException>(
				delegate()
				{
					healthyReader.Position = 0;
				}
			);

			healthyReader.Dispose();
			healthyReader.Dispose();
			AssertDisposed(healthyReader);

			BoundedBitReader faultedReader = new BoundedBitReader(new Code("101"));
			EndOfStreamException end = Assert.Throws<EndOfStreamException>(
				delegate()
				{
					faultedReader.ReadBits(4);
				}
			);
			AssertFaulted(faultedReader, end);

			// Precedence while faulted: NotSupported and argument checks still precede faulted state.
			Assert.Throws<NotSupportedException>(
				delegate()
				{
					faultedReader.WriteBits(null!);
				}
			);
			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					faultedReader.ReadBits(-1);
				}
			);
			Assert.Throws<NotSupportedException>(
				delegate()
				{
					faultedReader.Position = 0;
				}
			);

			faultedReader.Dispose();
			faultedReader.Dispose();
			AssertDisposed(faultedReader);
		}
		#endregion

		#region private functions
		private static Code BuildDeterministicCode(int length)
		{
			CodeBuilder builder = new CodeBuilder(length);
			for (int i = 0; i < length; ++i)
			{
				// Deterministic non-periodic pattern so shifted or zero-filled reads cannot match.
				int bit = ((i * 5) + (i / 3) + 1) & 1;
				builder[i] = bit;
			}

			return builder.Build();
		}

		private static void AssertFaulted(
			BoundedBitReader reader,
			EndOfStreamException expectedInner
		)
		{
			InvalidOperationException readOne = Assert.Throws<InvalidOperationException>(
				delegate()
				{
					reader.ReadBits(1);
				}
			);
			Assert.Same(expectedInner, readOne.InnerException);

			InvalidOperationException readZero = Assert.Throws<InvalidOperationException>(
				delegate()
				{
					reader.ReadBits(0);
				}
			);
			Assert.Same(expectedInner, readZero.InnerException);

			InvalidOperationException align = Assert.Throws<InvalidOperationException>(
				delegate()
				{
					reader.AlignToNextByteBoundary();
				}
			);
			Assert.Same(expectedInner, align.InnerException);

			InvalidOperationException flush = Assert.Throws<InvalidOperationException>(
				delegate()
				{
					reader.Flush();
				}
			);
			Assert.Same(expectedInner, flush.InnerException);
		}

		private static void AssertDisposed(BoundedBitReader reader)
		{
			Assert.False(reader.CanRead);
			Assert.False(reader.CanWrite);
			Assert.False(reader.CanSeek);

			ObjectDisposedException position = Assert.Throws<ObjectDisposedException>(
				delegate()
				{
					long unused = reader.Position;
				}
			);
			Assert.Equal(nameof(BoundedBitReader), position.ObjectName);

			ObjectDisposedException read = Assert.Throws<ObjectDisposedException>(
				delegate()
				{
					reader.ReadBits(-1);
				}
			);
			Assert.Equal(nameof(BoundedBitReader), read.ObjectName);

			ObjectDisposedException write = Assert.Throws<ObjectDisposedException>(
				delegate()
				{
					reader.WriteBits(null!);
				}
			);
			Assert.Equal(nameof(BoundedBitReader), write.ObjectName);

			ObjectDisposedException align = Assert.Throws<ObjectDisposedException>(
				delegate()
				{
					reader.AlignToNextByteBoundary();
				}
			);
			Assert.Equal(nameof(BoundedBitReader), align.ObjectName);

			ObjectDisposedException flush = Assert.Throws<ObjectDisposedException>(
				delegate()
				{
					reader.Flush();
				}
			);
			Assert.Equal(nameof(BoundedBitReader), flush.ObjectName);
		}
		#endregion
	}
}
