using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	internal sealed class DiskLogTestHarness : IDisposable
	{
		#region static fields
		private static int _nextDirectoryNumber;
		#endregion

		#region constructors
		public DiskLogTestHarness()
			: this(NullLogFaultHook.Instance)
		{
		}

		public DiskLogTestHarness(ILogFaultHook faultHook)
		{
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));

			int directoryNumber = Interlocked.Increment(ref _nextDirectoryNumber);
			RootDirectory = Path.Combine(
				Path.GetTempPath(),
				"brp-disk-log-" + directoryNumber.ToString("D8")
			);
			if(Directory.Exists(RootDirectory))
				Directory.Delete(RootDirectory, true);
			Directory.CreateDirectory(RootDirectory);
			FaultHook = faultHook;
			Provider = new DiskLogProvider(RootDirectory, faultHook);
		}
		#endregion

		#region properties
		public string RootDirectory
		{
			get;
		}

		public ILogFaultHook FaultHook
		{
			get;
		}

		public DiskLogProvider Provider
		{
			get;
			private set;
		}
		#endregion

		#region methods
		public async Task<ILog> CreateLogAsync(
			Guid logId,
			long segmentCapacityBits,
			Code writerToken,
			int integrityVersion = LogIntegrityProfile.CurrentVersion
		)
		{
			LogDefinition definition = LogTestHelpers.CreateDefinition(logId, segmentCapacityBits, integrityVersion);
			return await Provider.CreateLogAsync(definition, segmentCapacityBits, writerToken);
		}

		public DiskLogProvider Reopen()
		{
			Provider.Dispose();
			Provider = new DiskLogProvider(RootDirectory, FaultHook);
			return Provider;
		}

		public string GetLogDirectory(Guid logId)
		{
			return DiskLogLayout.GetLogDirectory(RootDirectory, logId);
		}

		public void Dispose()
		{
			Provider.Dispose();
			TryDeleteDirectory(RootDirectory);
		}
		#endregion

		#region private methods
		private static void TryDeleteDirectory(string path)
		{
			try
			{
				if(Directory.Exists(path))
					Directory.Delete(path, true);
			}
			catch(IOException)
			{
			}
			catch(UnauthorizedAccessException)
			{
			}
		}
		#endregion
	}
}
