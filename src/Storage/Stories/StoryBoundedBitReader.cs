using BigRedProf.Data.Core;
using System;
using System.IO;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// A read-only <see cref="BitStream"/> over an exact committed bit prefix.
	/// Unused padding in the final packed byte is never exposed as input.
	/// </summary>
	internal sealed class StoryBoundedBitReader : BitStream
	{
		#region fields
		private readonly StoryBitBuffer _buffer;
		#endregion

		#region constructors
		/// <summary>
		/// Wraps the exact bits available for one decode attempt.
		/// </summary>
		/// <param name="buffer">The committed bits. Must not be null.</param>
		public StoryBoundedBitReader(StoryBitBuffer buffer)
		{
			if(buffer == null)
				throw new ArgumentNullException(nameof(buffer));
			_buffer = buffer;
		}
		#endregion

		#region BitStream properties
		/// <inheritdoc/>
		public override bool CanRead
		{
			get
			{
				return !IsDisposed;
			}
		}

		/// <inheritdoc/>
		public override bool CanWrite
		{
			get
			{
				return false;
			}
		}

		/// <inheritdoc/>
		public override bool CanSeek
		{
			get
			{
				return false;
			}
		}
		#endregion

		#region BitStream methods
		/// <inheritdoc/>
		public override Code ReadBits(int bitCount)
		{
			PrepareRead(bitCount);
			if(bitCount == 0)
				return new Code(0);

			Code code = null!;
			RunIo(
				delegate()
				{
					long remaining = _buffer.Length - Position;
					if(bitCount > remaining)
						throw new EndOfStreamException();

					code = ReadExactBits((int)Position, bitCount);
					AdvancePosition(bitCount);
				}
			);

			return code;
		}

		/// <inheritdoc/>
		public override void WriteBits(Code code)
		{
			PrepareWrite(code);
		}

		/// <inheritdoc/>
		public override void AlignToNextByteBoundary()
		{
			PrepareOperation();

			int offsetIntoByte = (int)(Position % 8);
			if(offsetIntoByte == 0)
				return;

			int skipped = 8 - offsetIntoByte;
			RunIo(
				delegate()
				{
					long remaining = _buffer.Length - Position;
					if(skipped > remaining)
						throw new EndOfStreamException();

					AdvancePosition(skipped);
				}
			);
		}

		/// <inheritdoc/>
		public override void Flush()
		{
			base.Flush();
		}
		#endregion

		#region private methods
		private Code ReadExactBits(
			int bitOffset,
			int bitCount
		)
		{
			CodeBuilder builder = new CodeBuilder(bitCount);
			for(int i = 0; i < bitCount; ++i)
				builder[i] = _buffer.GetBit(bitOffset + i);

			return builder.Build();
		}
		#endregion
	}
}
