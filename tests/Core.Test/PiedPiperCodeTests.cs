using BigRedProf.Data.Core;
using System;
using System.IO;
using Xunit;

namespace BigRedProf.Data.Test
{
	public class PiedPiperCodeTests
	{
		#region constants
		private const string SchemaId = "741a2fda-f1d8-4d26-bc99-15b62c4b5b0b";
		#endregion

		#region methods
		[Theory]
		[InlineData(true, 13, 1, false)]
		[InlineData(false, 13, 1, false)]
		[InlineData(true, 0, 14, false)]
		[InlineData(false, 0, 14, false)]
		[InlineData(true, 13, 0, true)]
		[InlineData(false, 13, 0, true)]
		public void UnpackModel_ShouldFaultWhenReadOrAlignmentExceedsCodeLength(
			bool useGenericOverload,
			int prefixLength,
			int readLength,
			bool align
		)
		{
			Code code = "10110100 11011";
			IPiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterPackRat(new TestPackRat(piedPiper, stream =>
			{
				if (prefixLength != 0)
					Assert.Equal(code, stream.ReadBits(prefixLength));

				try
				{
					if (align)
						stream.AlignToNextByteBoundary();

					return stream.ReadBits(readLength);
				}
				catch (EndOfStreamException exception)
				{
					Assert.Equal(prefixLength, stream.Position);
					Assert.Same(exception, Assert.Throws<InvalidOperationException>(() => stream.ReadBits(0)).InnerException);
					Assert.Same(exception, Assert.Throws<InvalidOperationException>(stream.AlignToNextByteBoundary).InnerException);
					Assert.Same(exception, Assert.Throws<InvalidOperationException>(stream.Flush).InnerException);
					Assert.Throws<ArgumentOutOfRangeException>(() => stream.ReadBits(-1));
					throw;
				}
			}), SchemaId);

			if (useGenericOverload)
				Assert.Throws<EndOfStreamException>(() => piedPiper.UnpackModel<Code>(code, SchemaId));
			else
				Assert.Throws<EndOfStreamException>(() => piedPiper.UnpackModel(code, SchemaId));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(8)]
		[InlineData(9)]
		[InlineData(10)]
		[InlineData(11)]
		[InlineData(12)]
		[InlineData(13)]
		[InlineData(14)]
		[InlineData(15)]
		[InlineData(16)]
		public void UnpackModel_ShouldReadExactlyTheCodeLength(int bitLength)
		{
			Code code = new Code(new byte[] { 0xA5, 0xFF }, bitLength);
			IPiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterPackRat(new TestPackRat(piedPiper, stream =>
			{
				Code result = stream.ReadBits(bitLength);
				Assert.Equal(new Code(0), stream.ReadBits(0));
				Assert.Equal(bitLength, stream.Position);
				Assert.Throws<EndOfStreamException>(() => stream.ReadBits(1));
				return result;
			}), SchemaId);

			Assert.Equal(code, piedPiper.UnpackModel<Code>(code, SchemaId));
			Assert.Equal(code, Assert.IsType<Code>(piedPiper.UnpackModel(code, SchemaId)));
		}

		[Theory]
		[InlineData(8)]
		[InlineData(13)]
		[InlineData(16)]
		public void UnpackModel_ShouldAlignWithinTheCodeLength(int bitLength)
		{
			Code code = new Code(new byte[] { 0xA5, 0x6B }, bitLength);
			IPiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterPackRat(new TestPackRat(piedPiper, stream =>
			{
				Assert.Equal(code[0, 3], stream.ReadBits(3));
				stream.AlignToNextByteBoundary();
				stream.AlignToNextByteBoundary();
				Assert.Equal(8, stream.Position);
				return stream.ReadBits(bitLength - 8);
			}), SchemaId);

			Assert.Equal(code[8, bitLength - 8], piedPiper.UnpackModel<Code>(code, SchemaId));
		}
		#endregion

		private sealed class TestPackRat : PackRat<Code>
		{
			#region fields
			private readonly Func<BitStream, Code> _unpack;
			#endregion

			#region constructors
			public TestPackRat(IPiedPiper piedPiper, Func<BitStream, Code> unpack)
				: base(piedPiper)
			{
				_unpack = unpack;
			}
			#endregion

			#region PackRat methods
			public override void PackModel(BitStream stream, Code model)
			{
				stream.WriteBits(model);
			}

			public override Code UnpackModel(BitStream stream)
			{
				return _unpack(stream);
			}
			#endregion
		}
	}
}
