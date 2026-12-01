using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;

namespace BigRedProf.Data.Tape
{
	public abstract class TapeProvider
	{
		#region constructors
		protected TapeProvider()
			: this(null)
		{
		}

		protected TapeProvider(IPiedPiper? piedPiper)
		{
			PiedPiper = piedPiper ?? new PiedPiper();
			EnsureTapePiedPiper(PiedPiper);
		}
		#endregion

		#region properties
		public IPiedPiper PiedPiper
		{
			get;
			private set;
		}
		#endregion

		#region protected methods
		internal static void EnsureTapePiedPiper(IPiedPiper piedPiper)
		{
			if (piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			EnsureCorePackRats(piedPiper);
			EnsureCoreTraits(piedPiper);
			EnsureTrait(piedPiper, new Trait(TapeTrait.ClientCheckpointCode, CoreSchema.Code));
			EnsureTrait(piedPiper, new Trait(TapeTrait.SeriesDescription, CoreSchema.TextUtf8));
			EnsureTrait(piedPiper, new Trait(TapeTrait.TapePosition, CoreSchema.Int32));
		}
		#endregion

		#region protected static methods
		/// <summary>
		/// Creates a <see cref="Tape"/> wrapping the given provider and ID. <see cref="Tape"/>'s
		/// constructor is internal because a tape has no meaning apart from the provider that
		/// backs it, but a provider implemented outside this assembly still needs to hand one
		/// back from <see cref="FetchAllTapesInternal"/> and <see cref="TryFetchTapeInternal"/>.
		/// This is that seam.
		/// </summary>
		protected static Tape CreateTape(TapeProvider provider, Guid tapeId)
		{
			return new Tape(provider, tapeId);
		}
		#endregion

		#region abstract methods
		/// <summary>
		/// Retrieves all tapes from the underlying data source.
		/// </summary>
		/// <returns>An <see cref="IEnumerable{T}"/> containing all tapes.</returns>
		abstract public IEnumerable<Tape> FetchAllTapesInternal();

		/// <summary>
		/// Attempts to retrieve a tape with the specified identifier.
		/// </summary>
		/// <param name="tapeId">The unique identifier of the tape to retrieve.</param>
		/// <param name="tape">
		/// When this method returns, contains the tape associated with the specified identifier, if the
		/// operation is successful; otherwise, <see langword="null"/>. This parameter is passed uninitialized.
		/// </param>
		/// <returns>
		/// <see langword="true"/> if the tape was successfully retrieved; otherwise, <see langword="false"/>.
		/// </returns>
		abstract public bool TryFetchTapeInternal(Guid tapeId, out Tape? tape);

		/// <summary>
		/// Reads a portion of the tape. Must be implemented by subclasses.
		/// </summary>
		abstract public byte[] ReadTapeInternal(Guid tapeId, int byteOffset, int byteLength);

		/// <summary>
		/// Reads a tape's label. Must be implemented by subclasses.
		/// </summary>
		/// <param name="tapeId">The tape identifier.</param>
		/// <returns></returns>
		abstract public byte[] ReadLabelInternal(Guid tapeId);

		/// <summary>
		/// Writes content to the tape. Must be implemented by subclasses.
		/// </summary>
		abstract public void WriteTapeInternal(Guid tapeId, byte[] data, int byteOffset, int byteLength);

		/// <summary>
		/// Writes a tape's label. Must be implemented by subclasses.
		/// </summary>
		/// <param name="tapeId">The tape identifier.</param>
		/// <param name="data">The label, as packed bytes.</param>
		abstract public void WriteLabelInternal(Guid tapeId, byte[] data);

		/// <summary>
		/// Adds a tape to the underlying data source.
		/// </summary>
		/// <param name="tape">The tape to add.</param>
		abstract public void AddTapeInternal(Tape tape);
		#endregion

		#region private static methods
		private static void EnsureCorePackRats(IPiedPiper piedPiper)
		{
			if(!piedPiper.IsPackRatRegistered(CoreSchema.Guid))
				piedPiper.RegisterCorePackRats();
		}

		private static void EnsureCoreTraits(IPiedPiper piedPiper)
		{
			if(!piedPiper.IsTraitDefined(CoreTrait.Id))
				piedPiper.DefineCoreTraits();
		}

		private static void EnsureTrait(IPiedPiper piedPiper, Trait trait)
		{
			if(!piedPiper.IsTraitDefined(trait.TraitId))
				piedPiper.DefineTrait(trait);
		}
		#endregion
	}
}
