using BigRedProf.Data.Core;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Provider operations for a content-addressed Vault of immutable Codes.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <remarks>
	/// The caller owns both streams. Deposit consumes <paramref name="source"/> from
	/// its current position for exactly <paramref name="bitLength"/> bits. Retrieve
	/// writes at the destination's current position. Both streams are left open.
	///
	/// BitStream has no remaining-length member, so the caller delimits a finite
	/// source by supplying the exact bit length. See docs/vault-v1.md §6.
	/// </remarks>
	[Experimental("BRPSTORAGE001")]
	public interface IVaultProvider
	{
		#region methods
		/// <summary>
		/// Publish one complete Code and return its multihash.
		/// </summary>
		/// <param name="source">Bits to consume. Must supply <paramref name="bitLength"/> bits.</param>
		/// <param name="bitLength">Exact logical length in bits. Zero is allowed.</param>
		/// <param name="expected">When non-null, must match the computed identity before publication.</param>
		/// <returns>The multihash of the deposited Code.</returns>
		Multihash Deposit(BitStream source, long bitLength, Multihash? expected);

		/// <summary>
		/// Transfer exactly the committed bits of <paramref name="id"/> to <paramref name="destination"/>.
		/// A missing Code fails before any bits are written.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <param name="destination">The stream that receives the bits.</param>
		void Retrieve(Multihash id, BitStream destination);

		/// <summary>
		/// Report whether the Code is committed and present. Does not scan content.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>True when the Code is present.</returns>
		bool Exists(Multihash id);

		/// <summary>
		/// Remove a present Code.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>True if this call removed a present Code; false if it was already absent.</returns>
		bool Destroy(Multihash id);

		/// <summary>
		/// Yield committed multihashes. A successful full pass includes every Code
		/// present throughout the pass. Failure must not look like exhaustion.
		/// </summary>
		/// <returns>The identities.</returns>
		IEnumerable<Multihash> Enumerate();
		#endregion
	}
}
