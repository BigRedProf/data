using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.Threading;

namespace BigRedProf.Data.StorageTest
{
	internal sealed class VaultTestHook : IVaultFaultHook
	{
		#region fields
		private readonly object _sync;
		private readonly List<VaultFaultPoint> _points;
		private readonly Dictionary<VaultFaultPoint, ManualResetEventSlim> _reached;
		private readonly Dictionary<VaultFaultPoint, ManualResetEventSlim> _release;
		private readonly Dictionary<VaultFaultPoint, Exception> _faults;
		#endregion

		#region constructors
		public VaultTestHook()
		{
			_sync = new object();
			_points = new List<VaultFaultPoint>();
			_reached = new Dictionary<VaultFaultPoint, ManualResetEventSlim>();
			_release = new Dictionary<VaultFaultPoint, ManualResetEventSlim>();
			_faults = new Dictionary<VaultFaultPoint, Exception>();
		}
		#endregion

		#region IVaultFaultHook methods
		public void OnPoint(VaultFaultPoint point, Multihash? id)
		{
			ManualResetEventSlim? reached = null;
			ManualResetEventSlim? release = null;
			Exception? fault = null;

			lock (_sync)
			{
				_points.Add(point);
				_reached.TryGetValue(point, out reached);
				_release.TryGetValue(point, out release);
				_faults.TryGetValue(point, out fault);
			}

			if (reached != null)
				reached.Set();

			if (release != null)
				release.Wait();

			if (fault != null)
				throw fault;
		}
		#endregion

		#region methods
		public void PauseAt(VaultFaultPoint point)
		{
			lock (_sync)
			{
				_reached[point] = new ManualResetEventSlim(false);
				_release[point] = new ManualResetEventSlim(false);
			}
		}

		public void WaitUntilReached(VaultFaultPoint point)
		{
			ManualResetEventSlim reached;
			lock (_sync)
			{
				reached = _reached[point];
			}

			reached.Wait();
		}

		public void Release(VaultFaultPoint point)
		{
			ManualResetEventSlim release;
			lock (_sync)
			{
				release = _release[point];
			}

			release.Set();
		}

		public void FailAt(VaultFaultPoint point, Exception fault)
		{
			lock (_sync)
			{
				_faults[point] = fault;
			}
		}

		public void ClearFaults()
		{
			lock (_sync)
			{
				_faults.Clear();
			}
		}

		public IReadOnlyList<VaultFaultPoint> Points
		{
			get
			{
				lock (_sync)
				{
					return _points.ToArray();
				}
			}
		}
		#endregion
	}
}
