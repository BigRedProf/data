using System;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// Fixed identifiers and timestamps shared by every rehearsal fixture.
	/// </summary>
	public static class FixtureIds
	{
		#region constants
		public static readonly DateTime EpochUtc = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
		#endregion

		#region functions
		/// <summary>
		/// Builds a deterministic GUID from a 16-bit family and a 16-bit index.
		/// </summary>
		/// <param name="family">Fixture family, for example 0xA100 for Dana and Alice.</param>
		/// <param name="index">Index within the family.</param>
		public static Guid Create(ushort family, ushort index)
		{
			byte[] bytes = new byte[16];
			bytes[0] = (byte)(family >> 8);
			bytes[1] = (byte)(family & 0xFF);
			bytes[2] = (byte)(index >> 8);
			bytes[3] = (byte)(index & 0xFF);
			bytes[4] = 0x40;
			bytes[5] = 0x00;
			bytes[6] = 0x80;
			bytes[7] = 0x00;
			bytes[8] = 0x00;
			bytes[9] = 0x00;
			bytes[10] = 0x00;
			bytes[11] = 0x00;
			bytes[12] = 0x00;
			bytes[13] = 0x00;
			bytes[14] = (byte)(family >> 8);
			bytes[15] = (byte)(index & 0xFF);
			return new Guid(bytes);
		}

		/// <summary>
		/// Returns a fixed UTC timestamp offset by whole seconds from the fixture epoch.
		/// </summary>
		/// <param name="secondOffset">Nonnegative second offset from <see cref="EpochUtc"/>.</param>
		public static DateTime Timestamp(int secondOffset)
		{
			if(secondOffset < 0)
				throw new ArgumentOutOfRangeException(nameof(secondOffset));

			return EpochUtc.AddSeconds(secondOffset);
		}
		#endregion
	}
}
