using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One complete Chronicle transaction: an ordered sequence of one or more entries.
	/// </summary>
	internal sealed class ChronicleTransaction
	{
		#region constructors
		/// <summary>
		/// Creates a transaction.
		/// </summary>
		/// <param name="entries">The ordered entries. Must not be null or empty.</param>
		public ChronicleTransaction(IReadOnlyList<ChronicleEntry> entries)
		{
			if(entries == null)
				throw new ArgumentNullException(nameof(entries));
			if(entries.Count < 1)
				throw new ChronicleEmptyTransactionException();

			Entries = entries;
		}
		#endregion

		#region properties
		/// <summary>
		/// The ordered constituent entries.
		/// </summary>
		public IReadOnlyList<ChronicleEntry> Entries
		{
			get;
		}
		#endregion
	}
}
