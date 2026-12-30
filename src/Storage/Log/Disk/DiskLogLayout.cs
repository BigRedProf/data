using System;
using System.IO;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// On-disk names and honest filesystem probes for <see cref="DiskLogProvider"/>.
	/// </summary>
	/// <remarks>
	/// Layout under the provider root:
	///
	/// logs/&lt;log-id&gt;/definition          immutable definition and incarnation
	/// logs/&lt;log-id&gt;/manifest            committed length, writer token and unfinished block
	/// logs/&lt;log-id&gt;/destroyed           durable destroyed marker
	/// logs/&lt;log-id&gt;/segments/&lt;n&gt;      finished blocks of one logical segment, never rewritten
	/// logs/&lt;log-id&gt;/digests/&lt;n&gt;       sealed-segment digest evidence
	/// logs/&lt;log-id&gt;/segment-checksums/&lt;n&gt; automatic sealed-segment content checksum, write-once
	/// logs/&lt;log-id&gt;/staging/            private append and metadata staging
	/// .brp-disk-log.lock                 exclusive root lock; not a log artifact
	///
	/// Membership probes use <see cref="File.GetAttributes(string)"/> so access
	/// failures cannot masquerade as absence.
	/// </remarks>
	internal static class DiskLogLayout
	{
		#region constants
		internal const string LogsDirectoryName = "logs";
		internal const string DefinitionFileName = "definition";
		internal const string ManifestFileName = "manifest";
		internal const string DestroyedFileName = "destroyed";
		internal const string SegmentsDirectoryName = "segments";
		internal const string DigestsDirectoryName = "digests";
		internal const string SegmentChecksumsDirectoryName = "segment-checksums";
		internal const string StagingDirectoryName = "staging";
		internal const string AccessProbeName = ".log-access-probe";
		internal const string RootLockFileName = ".brp-disk-log.lock";
		internal const int StreamChunkBits = 8 * 1024 * 1024;

		/// <summary>
		/// The unit written to a segment file. Bits of an unfinished block live in the manifest.
		/// </summary>
		internal const int BlockBits = 4 * 1024 * 8;
		#endregion

		#region functions
		/// <summary>
		/// Returns the logs directory under the provider root.
		/// </summary>
		/// <param name="rootDirectory">The provider root. Must not be null.</param>
		/// <returns>The logs directory path.</returns>
		public static string GetLogsRoot(string rootDirectory)
		{
			return Path.Combine(rootDirectory, LogsDirectoryName);
		}

		/// <summary>
		/// Returns the exclusive root lock file path. This file is not a log
		/// directory or recovery artifact.
		/// </summary>
		/// <param name="rootDirectory">The provider root. Must not be null.</param>
		/// <returns>The root lock file path.</returns>
		public static string GetRootLockPath(string rootDirectory)
		{
			return Path.Combine(rootDirectory, RootLockFileName);
		}

		/// <summary>
		/// Returns the per-log directory.
		/// </summary>
		/// <param name="rootDirectory">The provider root. Must not be null.</param>
		/// <param name="logId">The log identifier.</param>
		/// <returns>The replica directory path.</returns>
		public static string GetLogDirectory(
			string rootDirectory,
			Guid logId
		)
		{
			return Path.Combine(GetLogsRoot(rootDirectory), logId.ToString("N"));
		}

		/// <summary>
		/// Returns the definition file path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The definition path.</returns>
		public static string GetDefinitionPath(string logDirectory)
		{
			return Path.Combine(logDirectory, DefinitionFileName);
		}

		/// <summary>
		/// Returns the manifest file path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The manifest path.</returns>
		public static string GetManifestPath(string logDirectory)
		{
			return Path.Combine(logDirectory, ManifestFileName);
		}

		/// <summary>
		/// Returns the destroyed-marker path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The destroyed-marker path.</returns>
		public static string GetDestroyedPath(string logDirectory)
		{
			return Path.Combine(logDirectory, DestroyedFileName);
		}

		/// <summary>
		/// Returns the segments directory path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The segments directory path.</returns>
		public static string GetSegmentsDirectory(string logDirectory)
		{
			return Path.Combine(logDirectory, SegmentsDirectoryName);
		}

		/// <summary>
		/// Returns the digests directory path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The digests directory path.</returns>
		public static string GetDigestsDirectory(string logDirectory)
		{
			return Path.Combine(logDirectory, DigestsDirectoryName);
		}

		/// <summary>
		/// Returns the automatic sealed-segment checksums directory path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The sealed-segment checksums directory path.</returns>
		public static string GetSegmentChecksumsDirectory(string logDirectory)
		{
			return Path.Combine(logDirectory, SegmentChecksumsDirectoryName);
		}

		/// <summary>
		/// Returns the staging directory path.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The staging directory path.</returns>
		public static string GetStagingDirectory(string logDirectory)
		{
			return Path.Combine(logDirectory, StagingDirectoryName);
		}

		/// <summary>
		/// Returns the packed-bit file path for one segment.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <returns>The segment file path.</returns>
		public static string GetSegmentPath(
			string logDirectory,
			long segmentNumber
		)
		{
			return Path.Combine(
				GetSegmentsDirectory(logDirectory),
				FormatSegmentName(segmentNumber)
			);
		}

		/// <summary>
		/// Returns the digest file path for one sealed segment.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <returns>The digest file path.</returns>
		public static string GetDigestPath(
			string logDirectory,
			long segmentNumber
		)
		{
			return Path.Combine(
				GetDigestsDirectory(logDirectory),
				FormatSegmentName(segmentNumber)
			);
		}

		/// <summary>
		/// Returns the automatic checksum file path for one sealed segment.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <returns>The sealed-segment checksum file path.</returns>
		public static string GetSegmentChecksumPath(
			string logDirectory,
			long segmentNumber
		)
		{
			return Path.Combine(
				GetSegmentChecksumsDirectory(logDirectory),
				FormatSegmentName(segmentNumber)
			);
		}

		/// <summary>
		/// Formats a segment number as a stable file name.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <returns>The file name.</returns>
		public static string FormatSegmentName(long segmentNumber)
		{
			return segmentNumber.ToString("D16");
		}

		/// <summary>
		/// Returns the packed byte count for a bit length.
		/// </summary>
		/// <param name="bitLength">The nonnegative bit length.</param>
		/// <returns>The packed byte count.</returns>
		public static long GetPackedByteCount(long bitLength)
		{
			if(bitLength < 0)
			{
				throw new LogInvalidRangeException(
					"Bit length cannot be negative."
				);
			}

			return (bitLength + 7) / 8;
		}

		/// <summary>
		/// Requires that <paramref name="path"/> is an accessible directory.
		/// </summary>
		/// <param name="path">The directory path. Must not be null.</param>
		/// <param name="unavailableMessage">The unavailability message. Must not be null.</param>
		public static void RequireAccessibleDirectory(
			string path,
			string unavailableMessage
		)
		{
			if(path == null)
				throw new ArgumentNullException(nameof(path));
			if(unavailableMessage == null)
				throw new ArgumentNullException(nameof(unavailableMessage));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch(Exception exception)
			{
				throw WrapStorageAccess(unavailableMessage, exception);
			}

			if((attributes & FileAttributes.Directory) == 0)
				throw new LogUnavailableException(unavailableMessage);

			try
			{
				File.GetAttributes(Path.Combine(path, AccessProbeName));
			}
			catch(FileNotFoundException)
			{
			}
			catch(DirectoryNotFoundException)
			{
			}
			catch(Exception exception)
			{
				throw WrapStorageAccess(unavailableMessage, exception);
			}
		}

		/// <summary>
		/// True when <paramref name="path"/> is an existing directory. A missing leaf
		/// returns false. Access failures and non-directories throw
		/// <see cref="LogUnavailableException"/>.
		/// </summary>
		/// <param name="path">The directory path. Must not be null.</param>
		/// <returns>True when the directory exists.</returns>
		public static bool DirectoryExists(string path)
		{
			if(path == null)
				throw new ArgumentNullException(nameof(path));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch(FileNotFoundException)
			{
				return false;
			}
			catch(DirectoryNotFoundException)
			{
				return false;
			}
			catch(Exception exception)
			{
				throw WrapStorageAccess(
					"The disk log could not inspect a storage directory.",
					exception
				);
			}

			if((attributes & FileAttributes.Directory) == 0)
			{
				throw new LogUnavailableException(
					"The disk log found a non-directory at a directory path."
				);
			}

			return true;
		}

		/// <summary>
		/// True when <paramref name="path"/> is an existing file. A missing leaf
		/// returns false. Access failures and directories throw
		/// <see cref="LogUnavailableException"/>.
		/// </summary>
		/// <param name="path">The file path. Must not be null.</param>
		/// <returns>True when the file exists.</returns>
		public static bool FileExists(string path)
		{
			if(path == null)
				throw new ArgumentNullException(nameof(path));

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch(FileNotFoundException)
			{
				return false;
			}
			catch(DirectoryNotFoundException)
			{
				return false;
			}
			catch(Exception exception)
			{
				throw WrapStorageAccess(
					"The disk log could not inspect a storage file.",
					exception
				);
			}

			if((attributes & FileAttributes.Directory) != 0)
			{
				throw new LogUnavailableException(
					"The disk log found a directory at a file path."
				);
			}

			return true;
		}

		/// <summary>
		/// Wraps an I/O or access failure as unavailable storage.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="exception">The inner cause. Must not be null.</param>
		/// <returns>The unavailable-storage exception.</returns>
		public static LogUnavailableException WrapStorageAccess(
			string message,
			Exception exception
		)
		{
			if(exception is LogUnavailableException unavailable)
				return unavailable;

			return new LogUnavailableException(message, exception);
		}

		/// <summary>
		/// Writes bytes to a new file and flushes them durably.
		/// </summary>
		/// <param name="path">The destination path. Must not be null.</param>
		/// <param name="bytes">The bytes to write. Must not be null.</param>
		public static void WriteAllBytesFlushed(
			string path,
			byte[] bytes
		)
		{
			if(path == null)
				throw new ArgumentNullException(nameof(path));
			if(bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			using(FileStream stream = new FileStream(
				path,
				FileMode.Create,
				FileAccess.Write,
				FileShare.None
			))
			{
				stream.Write(bytes, 0, bytes.Length);
				stream.Flush(true);
			}
		}

		/// <summary>
		/// Publishes a flushed temporary file by rename, replacing any existing file.
		/// </summary>
		/// <param name="temporaryPath">The flushed temporary path. Must not be null.</param>
		/// <param name="destinationPath">The destination path. Must not be null.</param>
		public static void PublishFile(
			string temporaryPath,
			string destinationPath
		)
		{
			if(temporaryPath == null)
				throw new ArgumentNullException(nameof(temporaryPath));
			if(destinationPath == null)
				throw new ArgumentNullException(nameof(destinationPath));

			if(FileExists(destinationPath))
			{
				File.Replace(temporaryPath, destinationPath, null);
			}
			else
			{
				File.Move(temporaryPath, destinationPath);
			}
		}

		/// <summary>
		/// Reads an entire small metadata file.
		/// </summary>
		/// <param name="path">The file path. Must not be null.</param>
		/// <returns>The file bytes.</returns>
		public static byte[] ReadAllBytes(string path)
		{
			if(path == null)
				throw new ArgumentNullException(nameof(path));

			using(FileStream stream = new FileStream(
				path,
				FileMode.Open,
				FileAccess.Read,
				FileShare.ReadWrite | FileShare.Delete
			))
			{
				if(stream.Length > int.MaxValue)
				{
					throw new LogCorruptStorageException(
						"A metadata file exceeded the supported size."
					);
				}

				byte[] bytes = new byte[(int)stream.Length];
				int read = 0;
				while(read < bytes.Length)
				{
					int chunk = stream.Read(bytes, read, bytes.Length - read);
					if(chunk == 0)
					{
						throw new LogCorruptStorageException(
							"A metadata file ended before its declared length."
						);
					}

					read += chunk;
				}

				return bytes;
			}
		}
		#endregion
	}
}
