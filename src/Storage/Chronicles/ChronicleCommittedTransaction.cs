using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// A complete committed transaction together with the bookmark at its exclusive end.
	/// C2 and C3 can consume this cursor result without decoding application schemas.
	/// </summary>
	internal sealed class ChronicleCommittedTransaction
	{
		#region constructors
		/// <summary>
		/// Creates a committed transaction view.
		/// </summary>
		/// <param name="transaction">The decoded transaction. Must not be null.</param>
		/// <param name="bookmark">The bookmark at the transaction end. Must not be null.</param>
		/// <param name="startBitOffset">The Chronicle bit offset of the first transaction bit.</param>
		/// <param name="endBitOffset">The exclusive Chronicle bit offset after the transaction.</param>
		public ChronicleCommittedTransaction(
			ChronicleTransaction transaction,
			ChronicleBookmark bookmark,
			long startBitOffset,
			long endBitOffset
		)
		{
			if(transaction == null)
				throw new ArgumentNullException(nameof(transaction));
			if(bookmark == null)
				throw new ArgumentNullException(nameof(bookmark));
			Transaction = transaction;
			Bookmark = bookmark;
			StartBitOffset = startBitOffset;
			EndBitOffset = endBitOffset;
		}
		#endregion

		#region properties
		/// <summary>
		/// The decoded transaction with Story identifiers resolved against replayed bindings.
		/// </summary>
		public ChronicleTransaction Transaction
		{
			get;
		}

		/// <summary>
		/// The Chronicle bookmark at the exclusive end of this transaction.
		/// </summary>
		public ChronicleBookmark Bookmark
		{
			get;
		}

		/// <summary>
		/// The Chronicle bit offset of the first bit of this transaction.
		/// </summary>
		public long StartBitOffset
		{
			get;
		}

		/// <summary>
		/// The exclusive Chronicle bit offset after this transaction.
		/// </summary>
		public long EndBitOffset
		{
			get;
		}
		#endregion
	}
}
