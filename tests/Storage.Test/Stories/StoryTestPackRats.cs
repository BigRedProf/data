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
		public const string CountingTextTrail = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4";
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

	internal sealed class CountingPackRat<T> : PackRat<T>
	{
		#region fields
		private readonly PackRat<T> _inner;
		#endregion

		#region constructors
		public CountingPackRat(
			IPiedPiper piedPiper,
			PackRat<T> inner
		)
			: base(piedPiper)
		{
			if(inner == null)
				throw new ArgumentNullException(nameof(inner));
			_inner = inner;
			DecodeCount = 0;
		}
		#endregion

		#region properties
		public int DecodeCount
		{
			get;
			private set;
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			T model
		)
		{
			_inner.PackModel(stream, model);
		}

		public override T UnpackModel(BitStream stream)
		{
			DecodeCount++;
			return _inner.UnpackModel(stream);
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
