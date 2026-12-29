using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Canonical dictionary key for a Story token: exact bits plus exact bit length.
	/// Code already implements value equality, but this struct copies the bits so a
	/// later mutation of a caller-owned Code cannot change a stored key.
	/// </summary>
	internal readonly struct ChronicleTokenKey : IEquatable<ChronicleTokenKey>
	{
		#region fields
		private readonly byte[] _bytes;
		private readonly int _length;
		#endregion

		#region constructors
		/// <summary>
		/// Copies the token bits into a stable key.
		/// </summary>
		/// <param name="token">The token. Must not be null.</param>
		public ChronicleTokenKey(Code token)
		{
			if(token == null)
				throw new ArgumentNullException(nameof(token));

			_length = token.Length;
			int byteCount = (_length + 7) / 8;
			_bytes = new byte[byteCount];
			for(int i = 0; i < _length; ++i)
			{
				if(token[i] == 1)
					_bytes[i / 8] |= (byte)(1 << (i % 8));
			}
		}
		#endregion

		#region properties
		/// <summary>
		/// The exact token length in bits.
		/// </summary>
		public int Length
		{
			get
			{
				return _length;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Rebuilds a Code with the same bits and length.
		/// </summary>
		/// <returns>A Code equal to the original token.</returns>
		public Code ToCode()
		{
			if(_length == 0)
				return new Code(0);

			return new Code(_bytes, _length);
		}

		/// <inheritdoc/>
		public bool Equals(ChronicleTokenKey other)
		{
			if(_length != other._length)
				return false;

			if(_bytes == null || other._bytes == null)
				return _bytes == other._bytes;

			if(_bytes.Length != other._bytes.Length)
				return false;

			for(int i = 0; i < _bytes.Length; ++i)
			{
				if(_bytes[i] != other._bytes[i])
					return false;
			}

			return true;
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			if(obj is ChronicleTokenKey other)
				return Equals(other);

			return false;
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			unchecked
			{
				int hashCode = _length;
				if(_bytes != null)
				{
					for(int i = 0; i < _bytes.Length; ++i)
						hashCode = (hashCode * 31) + _bytes[i];
				}

				return hashCode;
			}
		}
		#endregion
	}
}
