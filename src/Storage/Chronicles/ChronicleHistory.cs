using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Replays committed Chronicle bits into complete transactions and token bindings.
	/// </summary>
	internal static class ChronicleHistory
	{
		#region functions
		/// <summary>
		/// Registers Chronicle PackRats on <paramref name="piedPiper"/> when absent.
		/// </summary>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		public static void EnsurePackRats(IPiedPiper piedPiper)
		{
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			if(!piedPiper.IsPackRatRegistered(CoreSchema.Code))
			{
				throw new InvalidOperationException(
					"Chronicle requires Core PackRats, including Code and TextTrail."
				);
			}

			if(!piedPiper.IsPackRatRegistered(ChronicleConstants.TransactionSchemaId))
			{
				piedPiper.RegisterPackRat(
					new ChronicleTransactionPackRat(piedPiper),
					ChronicleConstants.TransactionSchemaId
				);
			}

			if(!piedPiper.IsPackRatRegistered(ChronicleConstants.StoryDefinitionSchemaId))
			{
				piedPiper.RegisterPackRat(
					new ChronicleStoryDefinitionPackRat(piedPiper),
					ChronicleConstants.StoryDefinitionSchemaId
				);
			}

			if(!piedPiper.IsPackRatRegistered(ChronicleConstants.MediaResourceRecordSchemaId))
			{
				piedPiper.RegisterPackRat(
					new MediaResourceRecordPackRat(piedPiper),
					ChronicleConstants.MediaResourceRecordSchemaId
				);
			}

			if(!piedPiper.IsPackRatRegistered(ChronicleConstants.RequestEnvelopeSchemaId))
			{
				piedPiper.RegisterPackRat(
					new ChronicleRequestEnvelopePackRat(piedPiper),
					ChronicleConstants.RequestEnvelopeSchemaId
				);
			}
		}

		/// <summary>
		/// Scans the currently committed prefix and returns every complete transaction.
		/// Stops at a partial tail without waiting.
		/// </summary>
		/// <param name="log">The Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The complete transactions in order.</returns>
		public static async ValueTask<ChronicleReplayResult> ReplayCommittedAsync(
			ILog log,
			IPiedPiper piedPiper,
			CancellationToken cancellationToken
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			EnsurePackRats(piedPiper);
			PackRat<ChronicleTransaction> packRat =
				piedPiper.GetPackRat<ChronicleTransaction>(
					ChronicleConstants.TransactionSchemaId
				);
			PackRat<ChronicleStoryDefinition> definitionPackRat =
				piedPiper.GetPackRat<ChronicleStoryDefinition>(
					ChronicleConstants.StoryDefinitionSchemaId
				);

			long committedBitLength = await log.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);

			ChronicleTokenTable tokens = new ChronicleTokenTable();
			List<ChronicleTransaction> transactions = new List<ChronicleTransaction>();
			List<long> endOffsets = new List<long>();
			StoryBitBuffer buffer = new StoryBitBuffer();
			long readOffset = 0;
			bool sawPartialTail = false;

			ILogReader reader = await log.OpenReaderAsync(0, cancellationToken).ConfigureAwait(false);
			try
			{
				while(readOffset < committedBitLength)
				{
					int remaining = committedBitLength - readOffset > int.MaxValue
						? int.MaxValue
						: (int)(committedBitLength - readOffset);
					int request = remaining;
					if(request > 4096)
						request = 4096;

					Code bits = await reader.ReadAvailableAsync(
						request,
						cancellationToken
					).ConfigureAwait(false);
					if(bits.Length == 0)
						break;

					buffer.Append(bits);
					readOffset += bits.Length;

					while(true)
					{
						DecodeAttempt attempt = TryDecodeTransaction(buffer, packRat);
						if(!attempt.IsComplete)
						{
							if(readOffset >= committedBitLength && buffer.Length > 0)
								sawPartialTail = true;
							break;
						}

						ChronicleTransaction resolved = ApplyTransaction(
							attempt.Transaction,
							tokens,
							definitionPackRat,
							transactions.Count == 0
						);
						long startOffset = readOffset - buffer.Length;
						long endOffset = checked(startOffset + attempt.BitCount);
						transactions.Add(resolved);
						endOffsets.Add(endOffset);
						buffer.DropPrefix(attempt.BitCount);
					}
				}
			}
			finally
			{
				await reader.DisposeAsync().ConfigureAwait(false);
			}

			if(transactions.Count == 0 && committedBitLength > 0)
				sawPartialTail = true;

			return new ChronicleReplayResult(
				tokens,
				transactions,
				endOffsets,
				committedBitLength,
				sawPartialTail
			);
		}

		/// <summary>
		/// Applies one decoded transaction to <paramref name="tokens"/>, resolving Story identifiers.
		/// </summary>
		/// <param name="transaction">The raw decoded transaction. Must not be null.</param>
		/// <param name="tokens">The token table to update. Must not be null.</param>
		/// <param name="definitionPackRat">The definition PackRat. Must not be null.</param>
		/// <param name="isGenesis">True when this is the first transaction.</param>
		/// <returns>The transaction with resolved Story identifiers.</returns>
		public static ChronicleTransaction ApplyTransaction(
			ChronicleTransaction transaction,
			ChronicleTokenTable tokens,
			PackRat<ChronicleStoryDefinition> definitionPackRat,
			bool isGenesis
		)
		{
			if(transaction == null)
				throw new ArgumentNullException(nameof(transaction));
			if(tokens == null)
				throw new ArgumentNullException(nameof(tokens));
			if(definitionPackRat == null)
				throw new ArgumentNullException(nameof(definitionPackRat));

			List<ChronicleEntry> resolvedEntries = new List<ChronicleEntry>(
				transaction.Entries.Count
			);
			for(int i = 0; i < transaction.Entries.Count; ++i)
			{
				ChronicleEntry raw = transaction.Entries[i];
				TextTrail storyId = tokens.GetRequiredStoryId(raw.StoryToken);
				if(isGenesis && !storyId.Equals(ChronicleConstants.StoryDefinitionsId))
				{
					throw new ChronicleGenesisException(
						"Every Genesis entry must address StoryDefinitions."
					);
				}

				if(storyId.Equals(ChronicleConstants.StoryDefinitionsId))
				{
					ChronicleStoryDefinition definition = UnpackDefinition(
						definitionPackRat,
						raw.Scribble
					);
					if(isGenesis && i == 0)
					{
						if(!definition.StoryId.Equals(ChronicleConstants.MediaResourceHistoryId))
						{
							throw new ChronicleGenesisException(
								"Genesis entry 0 must define MediaResourceHistory."
							);
						}
					}

					try
					{
						tokens.DefineToken(definition.Token, definition.StoryId, definition.SchemaId);
					}
					catch(ChronicleTokenConflictException exception)
					{
						if(isGenesis)
						{
							throw new ChronicleGenesisException(
								"Genesis contained conflicting Story bindings.",
								exception
							);
						}

						throw;
					}
				}

				ChronicleEntry resolved = new ChronicleEntry(
					raw.StoryToken,
					storyId,
					raw.Scribble
				);
				resolvedEntries.Add(resolved);
			}

			if(isGenesis && !tokens.HasMediaResourceHistory())
			{
				throw new ChronicleGenesisException(
					"A complete first transaction must define MediaResourceHistory."
				);
			}

			return new ChronicleTransaction(resolvedEntries);
		}

		/// <summary>
		/// Unpacks a StoryDefinitions scribble.
		/// </summary>
		/// <param name="definitionPackRat">The definition PackRat. Must not be null.</param>
		/// <param name="scribble">The exact scribble bits. Must not be null.</param>
		/// <returns>The definition.</returns>
		public static ChronicleStoryDefinition UnpackDefinition(
			PackRat<ChronicleStoryDefinition> definitionPackRat,
			Code scribble
		)
		{
			try
			{
				return ChronicleBitCodec.UnpackModel(definitionPackRat, scribble);
			}
			catch(Exception exception)
			{
				throw new ChronicleHistoryException(
					"A StoryDefinitions scribble could not be decoded.",
					exception
				);
			}
		}

		/// <summary>
		/// Tries to decode one complete transaction from the front of <paramref name="buffer"/>.
		/// </summary>
		/// <param name="buffer">The decode buffer. Must not be null.</param>
		/// <param name="packRat">The transaction PackRat. Must not be null.</param>
		/// <returns>The decode attempt.</returns>
		public static DecodeAttempt TryDecodeTransaction(
			StoryBitBuffer buffer,
			PackRat<ChronicleTransaction> packRat
		)
		{
			if(buffer == null)
				throw new ArgumentNullException(nameof(buffer));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			if(buffer.Length == 0)
				return DecodeAttempt.Incomplete();

			StoryBoundedBitReader bitReader = new StoryBoundedBitReader(buffer);
			try
			{
				ChronicleTransaction transaction = packRat.UnpackModel(bitReader);
				long consumed = bitReader.Position;
				if(consumed <= 0)
				{
					throw new ChronicleHistoryException(
						"A successful transaction decode must consume at least one bit."
					);
				}

				if(consumed > int.MaxValue)
				{
					throw new ChronicleHistoryException(
						"A decoded transaction exceeded the in-memory Code length."
					);
				}

				return DecodeAttempt.Complete(transaction, (int)consumed);
			}
			catch(EndOfStreamException)
			{
				return DecodeAttempt.Incomplete();
			}
			catch(InvalidOperationException exception)
			{
				if(IsTruncatedInput(exception))
					return DecodeAttempt.Incomplete();

				throw;
			}
			finally
			{
				bitReader.Dispose();
			}
		}

		private static bool IsTruncatedInput(Exception exception)
		{
			Exception? current = exception;
			while(current != null)
			{
				if(current is EndOfStreamException)
					return true;

				current = current.InnerException;
			}

			return false;
		}
		#endregion

		#region nested types
		/// <summary>
		/// The result of replaying a committed prefix.
		/// </summary>
		internal sealed class ChronicleReplayResult
		{
			#region constructors
			public ChronicleReplayResult(
				ChronicleTokenTable tokens,
				IReadOnlyList<ChronicleTransaction> transactions,
				IReadOnlyList<long> endOffsets,
				long committedBitLength,
				bool sawPartialTail
			)
			{
				Tokens = tokens;
				Transactions = transactions;
				EndOffsets = endOffsets;
				CommittedBitLength = committedBitLength;
				SawPartialTail = sawPartialTail;
			}
			#endregion

			#region properties
			public ChronicleTokenTable Tokens
			{
				get;
			}

			public IReadOnlyList<ChronicleTransaction> Transactions
			{
				get;
			}

			public IReadOnlyList<long> EndOffsets
			{
				get;
			}

			public long CommittedBitLength
			{
				get;
			}

			public bool SawPartialTail
			{
				get;
			}
			#endregion
		}

		/// <summary>
		/// One transaction decode attempt.
		/// </summary>
		internal readonly struct DecodeAttempt
		{
			#region constructors
			private DecodeAttempt(
				bool isComplete,
				ChronicleTransaction transaction,
				int bitCount
			)
			{
				IsComplete = isComplete;
				Transaction = transaction;
				BitCount = bitCount;
			}
			#endregion

			#region properties
			public bool IsComplete
			{
				get;
			}

			public ChronicleTransaction Transaction
			{
				get;
			}

			public int BitCount
			{
				get;
			}
			#endregion

			#region functions
			public static DecodeAttempt Complete(
				ChronicleTransaction transaction,
				int bitCount
			)
			{
				return new DecodeAttempt(true, transaction, bitCount);
			}

			public static DecodeAttempt Incomplete()
			{
				return new DecodeAttempt(false, null!, 0);
			}
			#endregion
		}
		#endregion
	}
}
