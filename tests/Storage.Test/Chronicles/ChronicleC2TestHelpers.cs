using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	internal static class ChronicleC2TestHelpers
	{
		#region constants
		public static readonly TextTrail UsersId = new TextTrail("Posterity", "Users");
		public static readonly TextTrail RoomsId = new TextTrail("Posterity", "Rooms");
		public static readonly TextTrail RequestsId = new TextTrail("Posterity", "Requests");
		public static readonly Code UsersToken = new Code("00000110");
		public static readonly Code RoomsToken = new Code("00000111");
		public static readonly Code RequestsToken = new Code("00001000");
		public static readonly Guid RussellResourceId = new Guid("c2c20000-0000-4000-8000-000000000001");
		public static readonly Guid JoeyResourceId = new Guid("c2c20000-0000-4000-8000-000000000002");
		public static readonly Guid RequestRussell = new Guid("c2c20000-0000-4000-8000-000000000011");
		public static readonly Guid RequestJoey = new Guid("c2c20000-0000-4000-8000-000000000012");
		public static readonly Guid RequestRussellAgain = new Guid("c2c20000-0000-4000-8000-000000000013");
		public static readonly Guid RequestRoom = new Guid("c2c20000-0000-4000-8000-000000000014");
		public static readonly Guid RequestLostReply = new Guid("c2c20000-0000-4000-8000-000000000015");
		public static readonly Guid RequestDependent = new Guid("c2c20000-0000-4000-8000-000000000016");
		public static readonly Guid CopyOnlineId = new Guid("c2c20000-0000-4000-8000-000000000021");
		public static readonly Guid CopyOfflineId = new Guid("c2c20000-0000-4000-8000-000000000022");
		public const string UserSchemaId = "c1c1aaaa-0000-4000-8000-000000000011";
		#endregion

		#region functions
		public static IPiedPiper CreatePiedPiper()
		{
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			piedPiper.RegisterPackRat(
				new UserNamePackRat(piedPiper),
				UserSchemaId
			);
			ChronicleHistory.EnsurePackRats(piedPiper);
			return piedPiper;
		}

		public static ChronicleStoryDefinition[] RehearsalDefinitions()
		{
			return new ChronicleStoryDefinition[]
			{
				new ChronicleStoryDefinition(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.GameToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				),
				new ChronicleStoryDefinition(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.CrowdToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				),
				new ChronicleStoryDefinition(UsersId, UsersToken, new Guid(UserSchemaId)),
				new ChronicleStoryDefinition(RoomsId, RoomsToken, new Guid(UserSchemaId)),
				new ChronicleStoryDefinition(
					RequestsId,
					RequestsToken,
					new Guid(ChronicleConstants.RequestEnvelopeSchemaId)
				)
			};
		}

		public static Code PhotoX()
		{
			return new Code("1011001");
		}

		public static VaultStore CreateMemoryVault()
		{
			return new VaultStore(new MemoryVaultProvider());
		}

		public static string CreateDiskVaultRoot(string suffix)
		{
			string root = Path.Combine(
				Path.GetTempPath(),
				"brp-c2-vault-" + suffix
			);
			if(Directory.Exists(root))
				Directory.Delete(root, true);

			Directory.CreateDirectory(root);
			return root;
		}

		public static void DeleteDiskVaultRoot(string root)
		{
			try
			{
				if(Directory.Exists(root))
					Directory.Delete(root, true);
			}
			catch(IOException)
			{
			}
			catch(UnauthorizedAccessException)
			{
			}
		}

		public static async Task<int> CountStoryValuesAsync(
			Chronicle chronicle,
			TextTrail storyId,
			string schemaId
		)
		{
			int count = 0;
			await using(IStoryteller<MutablePayload> teller =
				await chronicle.GetStorytellerAsync<MutablePayload>(
					storyId,
					schemaId
				))
			{
				while(await teller.HasScribbleForMeAsync())
				{
					await teller.TellAsync();
					count++;
				}
			}

			return count;
		}
		#endregion
	}

	internal sealed class UserName
	{
		#region constructors
		public UserName(string value)
		{
			Value = value;
		}
		#endregion

		#region fields
		public string Value;
		#endregion
	}

	internal sealed class UserNamePackRat : PackRat<UserName>
	{
		#region constructors
		public UserNamePackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			UserName model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			PackRat<string> textPackRat = PiedPiper.GetPackRat<string>(CoreSchema.TextUtf8);
			textPackRat.PackModel(stream, model.Value);
		}

		public override UserName UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			PackRat<string> textPackRat = PiedPiper.GetPackRat<string>(CoreSchema.TextUtf8);
			return new UserName(textPackRat.UnpackModel(stream));
		}
		#endregion
	}

	internal sealed class CountingProjectionState
	{
		#region constructors
		public CountingProjectionState()
		{
			AppliedTransactions = 0;
			Values = new List<int>();
		}

		public CountingProjectionState(
			int appliedTransactions,
			List<int> values
		)
		{
			AppliedTransactions = appliedTransactions;
			Values = values;
		}
		#endregion

		#region fields
		public int AppliedTransactions;
		public List<int> Values;
		#endregion

		#region functions
		public static CountingProjectionState Clone(CountingProjectionState state)
		{
			List<int> values = new List<int>();
			for(int i = 0; i < state.Values.Count; ++i)
				values.Add(state.Values[i]);

			return new CountingProjectionState(state.AppliedTransactions, values);
		}

		public static void Apply(
			CountingProjectionState state,
			ChronicleCommittedTransaction committed
		)
		{
			state.AppliedTransactions++;
			state.Values.Add(committed.Transaction.Entries.Count);
		}
		#endregion
	}

	internal sealed class ControllableProjectionHook : IChronicleProjectionHook
	{
		#region fields
		private bool _failBeforeCommit;
		private bool _failAfterCommit;
		#endregion

		#region methods
		public void FailBeforeCommit()
		{
			_failBeforeCommit = true;
		}

		public void FailAfterCommit()
		{
			_failAfterCommit = true;
		}

		public void BeforeCommit()
		{
			if(_failBeforeCommit)
			{
				_failBeforeCommit = false;
				throw new InvalidOperationException("projection interrupted before commit");
			}
		}

		public void AfterCommit()
		{
			if(_failAfterCommit)
			{
				_failAfterCommit = false;
				throw new InvalidOperationException("projection interrupted after commit");
			}
		}
		#endregion
	}
}
