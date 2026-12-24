using BigRedProf.Data.Core;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Optional seam invoked at Vault operation boundaries. Implementations may block
	/// until a test releases them, or throw to inject a deterministic fault.
	/// </summary>
	internal interface IVaultFaultHook
	{
		#region methods
		/// <summary>
		/// Called at <paramref name="point"/>. <paramref name="id"/> is the multihash
		/// when the operation already knows it; otherwise null.
		/// </summary>
		/// <param name="point">The boundary that was reached.</param>
		/// <param name="id">The Code identity, if known.</param>
		void OnPoint(VaultFaultPoint point, Multihash? id);
		#endregion
	}
}
