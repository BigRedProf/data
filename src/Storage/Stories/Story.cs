using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// A log with an agreement about how to read its bits as a sequence of models.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class Story
	{
		#region fields
		private readonly ILog _log;
		private readonly IPiedPiper _piedPiper;
		#endregion

		#region constructors
		/// <summary>
		/// Borrows a log handle and PiedPiper. Both must stay alive while the Story is used.
		/// </summary>
		/// <param name="log">The log handle. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper that resolves schemas. Must not be null.</param>
		public Story(
			ILog log,
			IPiedPiper piedPiper
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));
			_log = log;
			_piedPiper = piedPiper;
		}
		#endregion

		#region properties
		/// <summary>
		/// The borrowed log handle.
		/// </summary>
		internal ILog Log
		{
			get
			{
				return _log;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Opens a scribe that packs <typeparamref name="T"/> with the agreed schema.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="writer">The borrowed writer. Must belong to this Story's log handle.</param>
		/// <param name="schemaId">The agreed schema identifier.</param>
		/// <returns>A scribe that borrows <paramref name="writer"/>.</returns>
		public IScribe<T> GetScribe<T>(
			ILogWriter writer,
			AttributeFriendlyGuid schemaId
		)
		{
			if(writer == null)
				throw new ArgumentNullException(nameof(writer));
			if(!object.ReferenceEquals(writer.Log, _log))
				throw new StoryWriterMismatchException();

			PackRat<T> packRat = ResolvePackRat<T>(schemaId);
			IScribe<T> scribe = new Scribe<T>(_log, writer, packRat);
			return scribe;
		}

		/// <summary>
		/// Opens an independent Storyteller at a committed offset.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="schemaId">The agreed schema identifier.</param>
		/// <param name="bitOffset">The starting offset. Must be in <c>[0, committed length]</c>.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A Storyteller that owns its log reader.</returns>
		public async ValueTask<IStoryteller<T>> GetStorytellerAsync<T>(
			AttributeFriendlyGuid schemaId,
			long bitOffset = 0,
			CancellationToken cancellationToken = default
		)
		{
			PackRat<T> packRat = ResolvePackRat<T>(schemaId);

			if(bitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"Bit offset cannot be negative."
				);
			}

			long committedBitLength = await _log.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(bitOffset > committedBitLength)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"A Storyteller cannot open past the committed length."
				);
			}

			ILogReader reader = await _log.OpenReaderAsync(
				bitOffset,
				cancellationToken
			).ConfigureAwait(false);
			IStoryteller<T> storyteller = new Storyteller<T>(
				_log,
				reader,
				packRat,
				bitOffset
			);
			return storyteller;
		}
		#endregion

		#region private methods
		private PackRat<T> ResolvePackRat<T>(AttributeFriendlyGuid schemaId)
		{
			PackRat<T> packRat = _piedPiper.GetPackRat<T>(schemaId);
			if(packRat == null)
			{
				throw new InvalidOperationException(
					"The PiedPiper returned no PackRat for the requested schema."
				);
			}

			return packRat;
		}
		#endregion
	}
}
