using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.IO;
using System.Threading;

namespace BigRedProf.Data.StorageTest
{
	internal abstract class VaultConformanceHarness : IDisposable
	{
		#region properties
		public abstract Vault Vault
		{
			get;
		}

		public abstract IVaultProvider Provider
		{
			get;
		}
		#endregion

		#region methods
		public abstract Vault CreateVault(IVaultFaultHook? hook);

		public abstract void DamageStoredContent(Multihash id, byte[] packedBytes, long bitLength);

		public abstract void SetUnavailable(bool unavailable);

		public abstract void Dispose();
		#endregion
	}

	internal sealed class MemoryVaultConformanceHarness : VaultConformanceHarness
	{
		#region fields
		private MemoryVaultProvider _provider;
		private Vault _vault;
		#endregion

		#region constructors
		public MemoryVaultConformanceHarness()
		{
			_provider = new MemoryVaultProvider();
			_vault = new Vault(_provider);
		}
		#endregion

		#region properties
		public override Vault Vault
		{
			get
			{
				return _vault;
			}
		}

		public override IVaultProvider Provider
		{
			get
			{
				return _provider;
			}
		}
		#endregion

		#region methods
		public override Vault CreateVault(IVaultFaultHook? hook)
		{
			_provider = new MemoryVaultProvider(hook);
			_vault = new Vault(_provider);
			return _vault;
		}

		public override void DamageStoredContent(Multihash id, byte[] packedBytes, long bitLength)
		{
			_provider.ReplaceStoredContent(id, packedBytes, bitLength);
		}

		public override void SetUnavailable(bool unavailable)
		{
			_provider.SetUnavailable(unavailable);
		}

		public override void Dispose()
		{
		}
		#endregion
	}

	internal sealed class DiskVaultConformanceHarness : VaultConformanceHarness
	{
		#region static fields
		private static long _nextDirectoryId;
		#endregion

		#region fields
		private readonly string _rootDirectory;
		private DiskVaultProvider? _provider;
		private Vault? _vault;
		#endregion

		#region constructors
		public DiskVaultConformanceHarness()
		{
			long id = Interlocked.Increment(ref _nextDirectoryId);
			_rootDirectory = Path.Combine(
				Path.GetTempPath(),
				"brp-disk-vault-" + id.ToString("D8") + "-" + Environment.ProcessId.ToString()
			);
			if (Directory.Exists(_rootDirectory))
				Directory.Delete(_rootDirectory, true);

			Directory.CreateDirectory(_rootDirectory);
		}
		#endregion

		#region properties
		public override Vault Vault
		{
			get
			{
				EnsureProvider(null);
				return _vault!;
			}
		}

		public override IVaultProvider Provider
		{
			get
			{
				EnsureProvider(null);
				return _provider!;
			}
		}

		public string RootDirectory
		{
			get
			{
				return _rootDirectory;
			}
		}

		public DiskVaultProvider DiskProvider
		{
			get
			{
				EnsureProvider(null);
				return _provider!;
			}
		}
		#endregion

		#region methods
		public override Vault CreateVault(IVaultFaultHook? hook)
		{
			_provider = new DiskVaultProvider(_rootDirectory, hook);
			_vault = new Vault(_provider);
			return _vault;
		}

		public Vault Reopen()
		{
			return CreateVault(null);
		}

		public override void DamageStoredContent(Multihash id, byte[] packedBytes, long bitLength)
		{
			EnsureProvider(null);
			_provider!.ReplaceStoredContent(id, packedBytes, bitLength);
		}

		public override void SetUnavailable(bool unavailable)
		{
			EnsureProvider(null);
			_provider!.SetUnavailable(unavailable);
		}

		public override void Dispose()
		{
			try
			{
				if (Directory.Exists(_rootDirectory))
					Directory.Delete(_rootDirectory, true);
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}

		private void EnsureProvider(IVaultFaultHook? hook)
		{
			if (_provider != null)
				return;

			_provider = new DiskVaultProvider(_rootDirectory, hook);
			_vault = new Vault(_provider);
		}
		#endregion
	}
}
