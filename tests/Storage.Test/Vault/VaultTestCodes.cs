using BigRedProf.Data.Core;
using System.IO;

namespace BigRedProf.Data.StorageTest
{
	internal static class VaultTestCodes
	{
		#region functions
		public static Code FromBits(string bits)
		{
			return new Code(bits);
		}

		public static Multihash IdentityOf(Code code)
		{
			return Multihash.FromCode(code, MultihashAlgorithm.Sha256);
		}

		public static StreamBitReader OpenReader(Code code, MemoryStream stream)
		{
			byte[] packedBytes = code.ToByteArray();
			stream.Write(packedBytes, 0, packedBytes.Length);
			stream.Position = 0;
			return new StreamBitReader(stream, leaveOpen: true);
		}
		#endregion
	}
}
