using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// An append-only buffer of exact committed bits used while decoding one scribble.
	/// </summary>
	internal sealed class StoryBitBuffer
	{
		#region fields
		private Code _bits;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty buffer.
		/// </summary>
		public StoryBitBuffer()
		{
			_bits = new Code(0);
		}
		#endregion

		#region properties
		/// <summary>
		/// The buffered bits, at their exact length.
		/// </summary>
		public Code Bits
		{
			get
			{
				return _bits;
			}
		}

		/// <summary>
		/// The number of buffered bits.
		/// </summary>
		public int Length
		{
			get
			{
				return _bits.Length;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends every bit of <paramref name="content"/>.
		/// </summary>
		/// <param name="content">The bits to append. Must not be null.</param>
		public void Append(Code content)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(content.Length == 0)
				return;

			int newLength = checked(_bits.Length + content.Length);
			if(newLength > Code.MaxLength)
			{
				throw new InvalidOperationException(
					"A Story decode buffer cannot exceed Code.MaxLength bits."
				);
			}

			CodeBuilder builder = new CodeBuilder(newLength);
			if(_bits.Length > 0)
				builder.SetRange(0, _bits);
			builder.SetRange(_bits.Length, content);
			_bits = builder.Build();
		}

		/// <summary>
		/// Drops the first <paramref name="bitCount"/> bits after a successful delivery.
		/// </summary>
		/// <param name="bitCount">The number of bits to drop.</param>
		public void DropPrefix(int bitCount)
		{
			if(bitCount < 0 || bitCount > _bits.Length)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitCount),
					"The drop count must be within the buffered length."
				);
			}

			if(bitCount == 0)
				return;

			if(bitCount == _bits.Length)
			{
				_bits = new Code(0);
				return;
			}

			_bits = _bits[bitCount, _bits.Length - bitCount];
		}
		#endregion
	}
}
