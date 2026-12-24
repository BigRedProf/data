using BigRedProf.Data.Core;
using System;
using System.IO;

namespace BigRedProf.Data.Storage.Test.Stories
{
	internal static class StoryTestSchemas
	{
		#region constants
		public const string ZeroBit = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1";
		public const string ZeroProgress = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2";
		public const string ReadUntilEnd = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3";
		#endregion
	}

	internal sealed class ZeroBitPackRat : PackRat<int>
	{
		#region constructors
		public ZeroBitPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			int model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
		}

		public override int UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			return 0;
		}
		#endregion
	}

	internal sealed class ZeroProgressPackRat : PackRat<int>
	{
		#region constructors
		public ZeroProgressPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			int model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			stream.WriteBits(new Code("1"));
		}

		public override int UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			return 7;
		}
		#endregion
	}

	internal sealed class ReadUntilEndPackRat : PackRat<int>
	{
		#region constructors
		public ReadUntilEndPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			int model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			stream.WriteBits(new Code("101"));
		}

		public override int UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			int bitCount = 0;
			try
			{
				while(true)
				{
					stream.ReadBits(1);
					bitCount++;
				}
			}
			catch(EndOfStreamException)
			{
				return bitCount;
			}
		}
		#endregion
	}
}
