using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A consistent snapshot of writer authority and committed length.
	/// </summary>
	internal sealed class WriterState
	{
		#region constructors
		/// <summary>
		/// Creates a writer-state snapshot.
		/// </summary>
		/// <param name="writerToken">The current writer token. Must not be null. Empty tokens are allowed.</param>
		/// <param name="committedBitLength">The committed length, in bits. Must be nonnegative.</param>
		public WriterState(
			Code writerToken,
			long committedBitLength
		)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			if(committedBitLength < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(committedBitLength),
					"Committed length cannot be negative."
				);
			}

			WriterToken = writerToken;
			CommittedBitLength = committedBitLength;
		}
		#endregion

		#region properties
		/// <summary>
		/// The current writer token.
		/// </summary>
		public Code WriterToken
		{
			get;
		}

		/// <summary>
		/// The committed length, in bits.
		/// </summary>
		public long CommittedBitLength
		{
			get;
		}
		#endregion
	}
}
