using BigRedProf.Data.Core;
using System;
using System.Security.Cryptography;
using System.Text;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Derives a stable logical Log ID for a virtual constituent Story.
	/// </summary>
	internal static class ChronicleIdentity
	{
		#region functions
		/// <summary>
		/// Derives the logical Log ID from the Chronicle identity and constituent TextTrail.
		/// </summary>
		/// <param name="chronicleLogId">The Chronicle / Log identity. Must not be empty.</param>
		/// <param name="storyId">The constituent Story identifier. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper used to pack the TextTrail. Must not be null.</param>
		/// <returns>A deterministic non-empty GUID.</returns>
		public static Guid DeriveConstituentLogId(
			Guid chronicleLogId,
			TextTrail storyId,
			IPiedPiper piedPiper
		)
		{
			if(chronicleLogId == Guid.Empty)
			{
				throw new ArgumentException(
					"Chronicle identity cannot be empty.",
					nameof(chronicleLogId)
				);
			}

			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			byte[] domainBytes = Encoding.UTF8.GetBytes(
				ChronicleConstants.ConstituentLogIdDomain
			);
			byte[] chronicleBytes = chronicleLogId.ToByteArray();
			Code packedTrail = piedPiper.PackModel(storyId, CoreSchema.TextTrail);
			byte[] packedTrailBytes = CopyBitsToBytes(packedTrail);
			byte[] lengthBytes = EncodeUnsignedBigEndian(packedTrail.Length);

			byte[] input = new byte[
				domainBytes.Length
				+ chronicleBytes.Length
				+ packedTrailBytes.Length
				+ lengthBytes.Length
			];
			int offset = 0;
			Buffer.BlockCopy(domainBytes, 0, input, offset, domainBytes.Length);
			offset += domainBytes.Length;
			Buffer.BlockCopy(chronicleBytes, 0, input, offset, chronicleBytes.Length);
			offset += chronicleBytes.Length;
			Buffer.BlockCopy(packedTrailBytes, 0, input, offset, packedTrailBytes.Length);
			offset += packedTrailBytes.Length;
			Buffer.BlockCopy(lengthBytes, 0, input, offset, lengthBytes.Length);

			byte[] digest;
			using(SHA256 sha256 = SHA256.Create())
			{
				digest = sha256.ComputeHash(input);
			}

			byte[] guidBytes = new byte[16];
			Buffer.BlockCopy(digest, 0, guidBytes, 0, 16);
			Guid derived = new Guid(guidBytes);
			if(derived == Guid.Empty)
				guidBytes[15] = 1;

			return new Guid(guidBytes);
		}
		#endregion

		#region private methods
		private static byte[] CopyBitsToBytes(Code bits)
		{
			int byteCount = (bits.Length + 7) / 8;
			byte[] bytes = new byte[byteCount];
			for(int i = 0; i < bits.Length; ++i)
			{
				if(bits[i] == 1)
					bytes[i / 8] |= (byte)(1 << (i % 8));
			}

			return bytes;
		}

		private static byte[] EncodeUnsignedBigEndian(long value)
		{
			ulong unsignedValue = (ulong)value;
			byte[] bytes = new byte[8];
			bytes[0] = (byte)(unsignedValue >> 56);
			bytes[1] = (byte)(unsignedValue >> 48);
			bytes[2] = (byte)(unsignedValue >> 40);
			bytes[3] = (byte)(unsignedValue >> 32);
			bytes[4] = (byte)(unsignedValue >> 24);
			bytes[5] = (byte)(unsignedValue >> 16);
			bytes[6] = (byte)(unsignedValue >> 8);
			bytes[7] = (byte)unsignedValue;
			return bytes;
		}
		#endregion
	}
}
