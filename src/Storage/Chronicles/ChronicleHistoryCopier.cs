using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Copies, follows, and resumes Chronicle history directly between a source
	/// Chronicle and a destination Log. Needs no Library catalog or binding.
	/// </summary>
	internal static class ChronicleHistoryCopier
	{
		#region functions
		/// <summary>
		/// Copies whole committed transactions from <paramref name="destinationBitOffset"/>
		/// through the current source tail, or through <paramref name="upToBookmark"/> when
		/// supplied. A caller resumes an interrupted copy by passing the destination's own
		/// current committed length back in on the next call.
		/// </summary>
		/// <param name="source">The source Chronicle. Must not be null.</param>
		/// <param name="destinationWriter">The destination writer. Must not be null.</param>
		/// <param name="destinationBitOffset">
		/// The destination's current committed length. Must already be a transaction boundary
		/// present at the source, for example zero or a previously returned progress offset.
		/// </param>
		/// <param name="upToBookmark">An optional boundary to stop at. Null copies through the current source tail.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The resulting copy progress.</returns>
		public static async ValueTask<ChronicleCopyProgress> CopyAsync(
			Chronicle source,
			ILogWriter destinationWriter,
			long destinationBitOffset,
			ChronicleBookmark? upToBookmark,
			CancellationToken cancellationToken = default
		)
		{
			if(source == null)
				throw new ArgumentNullException(nameof(source));
			if(destinationWriter == null)
				throw new ArgumentNullException(nameof(destinationWriter));
			if(destinationBitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(destinationBitOffset),
					"The destination offset cannot be negative."
				);
			}

			long copiedBitOffset = destinationBitOffset;
			ChronicleBookmark? lastBookmark = null;
			int transactionsCopied = 0;

			await using(ChronicleTransactionReader reader = await ChronicleTransactionReader.OpenAsync(
				source,
				cancellationToken
			).ConfigureAwait(false))
			{
				await using(ILogReader rawReader = await source.Log.OpenReaderAsync(
					destinationBitOffset,
					cancellationToken
				).ConfigureAwait(false))
				{
					while(await reader.HasTransactionAsync(cancellationToken).ConfigureAwait(false))
					{
						ChronicleCommittedTransaction committed = await reader.ReadAsync(
							cancellationToken
						).ConfigureAwait(false);
						if(committed.EndBitOffset <= copiedBitOffset)
							continue;

						if(upToBookmark != null && committed.StartBitOffset >= upToBookmark.BitOffset)
							break;

						long bitCount = committed.EndBitOffset - copiedBitOffset;
						Code bits = await ReadExactAsync(
							rawReader,
							bitCount,
							cancellationToken
						).ConfigureAwait(false);
						await destinationWriter.AppendAsync(
							copiedBitOffset,
							bits,
							cancellationToken
						).ConfigureAwait(false);

						copiedBitOffset = committed.EndBitOffset;
						lastBookmark = committed.Bookmark;
						transactionsCopied++;

						if(upToBookmark != null && committed.EndBitOffset >= upToBookmark.BitOffset)
							break;
					}
				}
			}

			return new ChronicleCopyProgress(copiedBitOffset, lastBookmark, transactionsCopied);
		}

		/// <summary>
		/// Repeatedly copies new committed transactions as they arrive, reporting progress
		/// after each pass that copies at least one transaction, until cancelled. Cancellation
		/// is the ordinary way to stop following; it surfaces as <see cref="OperationCanceledException"/>.
		/// </summary>
		/// <param name="source">The source Chronicle. Must not be null.</param>
		/// <param name="destinationWriter">The destination writer. Must not be null.</param>
		/// <param name="destinationBitOffset">The destination's current committed length.</param>
		/// <param name="onProgress">Invoked after each pass that copies at least one transaction, or null.</param>
		/// <param name="cancellationToken">Cancelled to stop following.</param>
		public static async ValueTask FollowAsync(
			Chronicle source,
			ILogWriter destinationWriter,
			long destinationBitOffset,
			Action<ChronicleCopyProgress>? onProgress,
			CancellationToken cancellationToken
		)
		{
			if(source == null)
				throw new ArgumentNullException(nameof(source));
			if(destinationWriter == null)
				throw new ArgumentNullException(nameof(destinationWriter));

			long bitOffset = destinationBitOffset;
			while(true)
			{
				cancellationToken.ThrowIfCancellationRequested();
				ChronicleCopyProgress progress = await CopyAsync(
					source,
					destinationWriter,
					bitOffset,
					null,
					cancellationToken
				).ConfigureAwait(false);
				if(progress.TransactionsCopied > 0)
				{
					bitOffset = progress.CopiedThroughBitOffset;
					onProgress?.Invoke(progress);
				}

				await using(ILogReader waiter = await source.Log.OpenReaderAsync(
					bitOffset,
					cancellationToken
				).ConfigureAwait(false))
				{
					await waiter.WaitForContentAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
		#endregion

		#region private functions
		private static async ValueTask<Code> ReadExactAsync(
			ILogReader reader,
			long bitCount,
			CancellationToken cancellationToken
		)
		{
			if(bitCount > Code.MaxLength)
			{
				throw new ChronicleHistoryException(
					"A single transaction exceeds the in-memory Code limit for copying."
				);
			}

			CodeBuilder builder = new CodeBuilder((int)bitCount);
			long filled = 0;
			while(filled < bitCount)
			{
				int remaining = (int)(bitCount - filled);
				Code chunk = await reader.ReadAvailableAsync(
					remaining,
					cancellationToken
				).ConfigureAwait(false);
				if(chunk.Length == 0)
				{
					throw new ChronicleHistoryException(
						"The source log ended before the expected transaction boundary."
					);
				}

				builder.SetRange((int)filled, chunk);
				filled += chunk.Length;
			}

			return builder.Build();
		}
		#endregion
	}

	/// <summary>
	/// Progress of one Chronicle history copy pass.
	/// </summary>
	internal sealed class ChronicleCopyProgress
	{
		#region constructors
		/// <summary>
		/// Creates a copy progress result.
		/// </summary>
		/// <param name="copiedThroughBitOffset">The destination's committed length after this pass.</param>
		/// <param name="lastBookmark">The bookmark of the last transaction copied this pass, or null when none was copied.</param>
		/// <param name="transactionsCopied">The number of whole transactions copied this pass.</param>
		public ChronicleCopyProgress(
			long copiedThroughBitOffset,
			ChronicleBookmark? lastBookmark,
			int transactionsCopied
		)
		{
			if(copiedThroughBitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(copiedThroughBitOffset),
					"The copied offset cannot be negative."
				);
			}

			if(transactionsCopied < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(transactionsCopied),
					"The transaction count cannot be negative."
				);
			}

			CopiedThroughBitOffset = copiedThroughBitOffset;
			LastBookmark = lastBookmark;
			TransactionsCopied = transactionsCopied;
		}
		#endregion

		#region properties
		/// <summary>
		/// The destination's committed length after this pass.
		/// </summary>
		public long CopiedThroughBitOffset
		{
			get;
		}

		/// <summary>
		/// The bookmark of the last transaction copied this pass, or null when none was copied.
		/// </summary>
		public ChronicleBookmark? LastBookmark
		{
			get;
		}

		/// <summary>
		/// The number of whole transactions copied this pass.
		/// </summary>
		public int TransactionsCopied
		{
			get;
		}
		#endregion
	}
}
