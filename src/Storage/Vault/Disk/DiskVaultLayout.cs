using BigRedProf.Data.Core;
using System;
using System.IO;
using System.Text;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// On-disk names and metadata encoding for <see cref="DiskVaultProvider"/>.
	/// </summary>
	/// <remarks>
	/// Layout under the provider root:
	///
	/// committed/&lt;digest-hex&gt;/data     packed Code bytes
	/// committed/&lt;digest-hex&gt;/length   8-byte big-endian logical bit length
	/// staging/&lt;unique&gt;/data|length    private deposit staging, never observable
	/// pending-removal/&lt;digest-hex&gt;    durable journal that removal has been decided
	///
	/// Publication is a same-volume directory rename of a flushed staging entry
	/// into committed/. Destroy writes the pending-removal journal before deleting
	/// the committed directory.
	/// </remarks>
	internal static class DiskVaultLayout
	{
		#region constants
		internal const string CommittedDirectoryName = "committed";
		internal const string StagingDirectoryName = "staging";
		internal const string PendingRemovalDirectoryName = "pending-removal";
		internal const string DataFileName = "data";
		internal const string LengthFileName = "length";
		internal const int LengthFileByteCount = 8;
		internal const int DigestByteCount = 32;
		internal const int DigestHexLength = 64;
		#endregion

		#region functions
		public static string GetCommittedRoot(string rootDirectory)
		{
			return Path.Combine(rootDirectory, CommittedDirectoryName);
		}

		public static string GetStagingRoot(string rootDirectory)
		{
			return Path.Combine(rootDirectory, StagingDirectoryName);
		}

		public static string GetPendingRemovalRoot(string rootDirectory)
		{
			return Path.Combine(rootDirectory, PendingRemovalDirectoryName);
		}

		public static string GetCommittedDirectory(string rootDirectory, string digestHex)
		{
			return Path.Combine(GetCommittedRoot(rootDirectory), digestHex);
		}

		public static string GetStagingDirectory(string rootDirectory, string stagingName)
		{
			return Path.Combine(GetStagingRoot(rootDirectory), stagingName);
		}

		public static string GetPendingRemovalPath(string rootDirectory, string digestHex)
		{
			return Path.Combine(GetPendingRemovalRoot(rootDirectory), digestHex);
		}

		public static string GetDataPath(string entryDirectory)
		{
			return Path.Combine(entryDirectory, DataFileName);
		}

		public static string GetLengthPath(string entryDirectory)
		{
			return Path.Combine(entryDirectory, LengthFileName);
		}

		public static string ToDigestHex(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			byte[] digest = id.Digest;
			if (digest.Length != DigestByteCount)
			{
				throw new ArgumentException(
					"SHA-256 digest length must be 32 bytes.",
					nameof(id)
				);
			}

			StringBuilder hex = new StringBuilder(DigestHexLength);
			for (int i = 0; i < digest.Length; ++i)
				hex.Append(digest[i].ToString("x2"));

			return hex.ToString();
		}

		public static bool TryParseDigestHex(string name, out byte[] digest)
		{
			digest = Array.Empty<byte>();
			if (name == null || name.Length != DigestHexLength)
				return false;

			byte[] parsed = new byte[DigestByteCount];
			for (int i = 0; i < DigestByteCount; ++i)
			{
				int high = ParseHexNibble(name[i * 2]);
				int low = ParseHexNibble(name[i * 2 + 1]);
				if (high < 0 || low < 0)
					return false;
				parsed[i] = (byte)((high << 4) | low);
			}

			digest = parsed;
			return true;
		}

		public static void WriteBitLength(string lengthPath, long bitLength)
		{
			byte[] bytes = new byte[LengthFileByteCount];
			ulong value = (ulong)bitLength;
			for (int i = LengthFileByteCount - 1; i >= 0; --i)
			{
				bytes[i] = (byte)(value & 0xFF);
				value >>= 8;
			}

			using (FileStream stream = new FileStream(lengthPath, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				stream.Write(bytes, 0, bytes.Length);
				stream.Flush(true);
			}
		}

		public static long ReadBitLength(string lengthPath)
		{
			byte[] bytes = new byte[LengthFileByteCount];
			using (FileStream stream = new FileStream(lengthPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
			{
				int read = 0;
				while (read < LengthFileByteCount)
				{
					int chunk = stream.Read(bytes, read, LengthFileByteCount - read);
					if (chunk == 0)
					{
						throw new VaultIntegrityException(
							"The stored bit-length metadata is truncated."
						);
					}

					read += chunk;
				}

				if (stream.ReadByte() != -1)
				{
					throw new VaultIntegrityException(
						"The stored bit-length metadata is longer than expected."
					);
				}
			}

			ulong value = 0;
			for (int i = 0; i < LengthFileByteCount; ++i)
				value = (value << 8) | bytes[i];

			if (value > long.MaxValue)
			{
				throw new VaultIntegrityException(
					"The stored bit length is outside the supported range."
				);
			}

			return (long)value;
		}

		public static void FlushFile(string path)
		{
			using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
			{
				stream.Flush(true);
			}
		}

		/// <summary>
		/// Require that <paramref name="path"/> is an accessible directory.
		/// A missing, unreadable, or non-directory layout path is unavailability,
		/// not absence of a Code.
		/// </summary>
		/// <param name="path">The directory path.</param>
		/// <param name="unavailableMessage">The unavailability message.</param>
		public static void RequireAccessibleDirectory(string path, string unavailableMessage)
		{
			if (path == null)
				throw new ArgumentNullException(nameof(path));
			if (unavailableMessage == null)
				throw new ArgumentNullException(nameof(unavailableMessage));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch (Exception exception)
			{
				throw WrapStorageAccess(unavailableMessage, exception);
			}

			if ((attributes & FileAttributes.Directory) == 0)
			{
				throw new VaultUnavailableException(
					unavailableMessage
				);
			}

			// GetAttributes on the directory itself can succeed even when the
			// directory cannot be traversed. Probe a child path so EACCES/EIO
			// surface instead of looking like an empty or absent store.
			try
			{
				File.GetAttributes(Path.Combine(path, ".vault-access-probe"));
			}
			catch (FileNotFoundException)
			{
			}
			catch (Exception exception)
			{
				throw WrapStorageAccess(unavailableMessage, exception);
			}
		}

		/// <summary>
		/// True when <paramref name="path"/> is an existing directory. A missing
		/// leaf returns false. A missing parent, access failure, or non-directory
		/// throws <see cref="VaultUnavailableException"/>.
		/// </summary>
		/// <param name="path">The directory path.</param>
		/// <returns>True when the directory exists.</returns>
		public static bool DirectoryExists(string path)
		{
			if (path == null)
				throw new ArgumentNullException(nameof(path));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch (FileNotFoundException)
			{
				return false;
			}
			catch (Exception exception)
			{
				throw WrapStorageAccess(
					"The Vault could not inspect a storage directory.",
					exception
				);
			}

			if ((attributes & FileAttributes.Directory) == 0)
			{
				throw new VaultUnavailableException(
					"The Vault found a non-directory at a directory path."
				);
			}

			return true;
		}

		/// <summary>
		/// True when <paramref name="path"/> is an existing file. A missing leaf
		/// returns false. A missing parent, access failure, or directory at the
		/// file path throws <see cref="VaultUnavailableException"/>.
		/// </summary>
		/// <param name="path">The file path.</param>
		/// <returns>True when the file exists.</returns>
		public static bool FileExists(string path)
		{
			if (path == null)
				throw new ArgumentNullException(nameof(path));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch (FileNotFoundException)
			{
				return false;
			}
			catch (Exception exception)
			{
				throw WrapStorageAccess(
					"The Vault could not inspect a storage file.",
					exception
				);
			}

			if ((attributes & FileAttributes.Directory) != 0)
			{
				throw new VaultUnavailableException(
					"The Vault found a directory at a file path."
				);
			}

			return true;
		}

		private static VaultUnavailableException WrapStorageAccess(string message, Exception exception)
		{
			if (exception is VaultUnavailableException unavailable)
				return unavailable;

			if (
				exception is IOException
				|| exception is UnauthorizedAccessException
			)
			{
				return new VaultUnavailableException(message, exception);
			}

			return new VaultUnavailableException(message, exception);
		}

		private static int ParseHexNibble(char value)
		{
			if (value >= '0' && value <= '9')
				return value - '0';
			if (value >= 'a' && value <= 'f')
				return value - 'a' + 10;
			if (value >= 'A' && value <= 'F')
				return value - 'A' + 10;
			return -1;
		}
		#endregion
	}
}
