using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// The immutable identity and layout of a log.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogDefinition : IEquatable<LogDefinition>
	{
		#region constructors
		/// <summary>
		/// Creates a log definition.
		/// </summary>
		/// <param name="logId">The unique log identifier. Must not be empty.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity, in bits.</param>
		/// <param name="integrityVersion">The integrity profile version. See <see cref="LogIntegrityProfile"/>.</param>
		public LogDefinition(
			Guid logId,
			long segmentCapacityBits,
			int integrityVersion
		)
		{
			if(logId == Guid.Empty)
				throw new ArgumentException("Log ID cannot be empty.", nameof(logId));

			if(segmentCapacityBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentCapacityBits),
					"Segment capacity must be a positive bit count."
				);
			}

			if(
				integrityVersion != LogIntegrityProfile.WholePrefixVersion
				&& integrityVersion != LogIntegrityProfile.HistoryTreeVersion
			)
			{
				throw new ArgumentOutOfRangeException(
					nameof(integrityVersion),
					"Only integrity versions 1 and 2 are supported."
				);
			}

			LogId = logId;
			SegmentCapacityBits = segmentCapacityBits;
			IntegrityVersion = integrityVersion;
		}
		#endregion

		#region properties
		/// <summary>
		/// The unique log identifier shared by valid replicas of this history.
		/// </summary>
		public Guid LogId
		{
			get;
		}

		/// <summary>
		/// The segment capacity, in content bits.
		/// </summary>
		public long SegmentCapacityBits
		{
			get;
		}

		/// <summary>
		/// The integrity profile version.
		/// </summary>
		public int IntegrityVersion
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when both definitions name the same log identity and layout.
		/// </summary>
		/// <param name="other">The other definition, or null.</param>
		/// <returns>True when the definitions are equal.</returns>
		public bool Equals(LogDefinition? other)
		{
			if(other == null)
				return false;

			if(LogId != other.LogId)
				return false;

			if(SegmentCapacityBits != other.SegmentCapacityBits)
				return false;

			return IntegrityVersion == other.IntegrityVersion;
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			return Equals(obj as LogDefinition);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return HashCode.Combine(LogId, SegmentCapacityBits, IntegrityVersion);
		}
		#endregion
	}
}
