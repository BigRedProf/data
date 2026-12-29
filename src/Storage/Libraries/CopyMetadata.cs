namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Optional operator notes for a copy. Metadata grants no authority.
	/// </summary>
	internal sealed class CopyMetadata
	{
		#region constructors
		/// <summary>
		/// Creates copy metadata.
		/// </summary>
		/// <param name="role">Optional role label, or null.</param>
		/// <param name="label">Optional human label, or null.</param>
		/// <param name="offline">True when the copy is currently disconnected.</param>
		/// <param name="verificationNotes">Optional historical verification notes, or null.</param>
		public CopyMetadata(
			string? role,
			string? label,
			bool offline,
			string? verificationNotes
		)
		{
			Role = role;
			Label = label;
			Offline = offline;
			VerificationNotes = verificationNotes;
		}
		#endregion

		#region properties
		/// <summary>
		/// Optional role. This value grants no writer authority.
		/// </summary>
		public string? Role
		{
			get;
		}

		/// <summary>
		/// Optional human-readable label.
		/// </summary>
		public string? Label
		{
			get;
		}

		/// <summary>
		/// True when the copy is currently disconnected.
		/// </summary>
		public bool Offline
		{
			get;
		}

		/// <summary>
		/// Optional historical verification notes.
		/// </summary>
		public string? VerificationNotes
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns a copy of this metadata with a new offline flag.
		/// </summary>
		/// <param name="offline">The replacement offline flag.</param>
		/// <returns>The updated metadata.</returns>
		public CopyMetadata WithOffline(bool offline)
		{
			return new CopyMetadata(Role, Label, offline, VerificationNotes);
		}
		#endregion
	}
}
