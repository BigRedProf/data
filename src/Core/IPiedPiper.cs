using BigRedProf.Data.Core.PackRats;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace BigRedProf.Data.Core
{
	/// <summary>
	/// A service for work withing models and <see cref="PackRat"/>s.
	/// </summary>
	public interface IPiedPiper
	{
		#region methods
		/// <summary>
		/// Registers a <see cref="PackRat{T}"/> for use with a specific schema identifier.
		/// </summary>
		/// <typeparam name="T">The type of model.</typeparam>
		/// <param name="packRat">The pack rat.</param>
		/// <param name="schemaId">The schema identifier.</param>
		void RegisterPackRat<T>(PackRat<T> packRat, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Returns the <see cref="PackRat{T}"/> registered for use with a specific schema identifier.
		/// </summary>
		/// <typeparam name="T">The type of model.</typeparam>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The pack rat.</returns>

		PackRat<T> GetPackRat<T>(AttributeFriendlyGuid schemaId);

		bool IsPackRatRegistered(AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Defines all the core traits such as <see cref="CoreTrait.Id"/>, <see cref="CoreTrait.Name"/>,
		/// and <see cref="CoreTrait.Content"/>.
		/// </summary>
		void DefineCoreTraits();

		/// <summary>
		/// Registers all the core pack rats such as <see cref="BooleanPackRat"/>, <see cref="TextPackRat"/>,
		/// and <see cref="Int32PackRat"/>.
		/// </summary>
		void RegisterCorePackRats();

		/// <summary>
		/// Registers pack rats for all the models in a given assembly decorated with
		/// <see cref="GeneratePackRatAttribute"/>.
		/// </summary>
		/// <param name="assembly">The assembly to reflect.</param>
		/// <remarks>
		/// This method is used in conjection with the pack rat compiler.
		/// 1. Decorate the models in a given assembly with pack rat attributes.
		/// 2. Run the pack rat compiler as part of the regular build.
		/// 3. In apps consuming the assembly, call this method at start-up
		/// to register the pack rats.
		/// </remarks>
		void RegisterPackRats(Assembly assembly);

		/// <summary>
		/// Registers a <see cref="Tokenizer{TModel}"/> for use with a specified tokenizer identifier.
		/// </summary>
		/// <typeparam name="TModel">The type of model.</typeparam>
		/// <param name="tokenizer">The tokenizer.</param>
		/// <param name="tokenizerId">The tokenizer identifier.</param>
		/// <remarks>
		/// Registering a tokenizer also registers a
		/// <see cref="BigRedProf.Data.Core.PackRats.TokenizedModelPackRat{TModel}"/> under the same
		/// identifier. This is what allows a tokenizer identifier to be used as the schema
		/// identifier of a packed field, packing that field as a small token reference instead of
		/// the full model.
		/// </remarks>
		void RegisterTokenizer<TModel>(Tokenizer<TModel> tokenizer, AttributeFriendlyGuid tokenizerId);

		/// <summary>
		/// Returns the <see cref="Tokenizer{TModel}"/> registered for use with a specific tokenizer
		/// identifier.
		/// </summary>
		/// <typeparam name="TModel">The type of model.</typeparam>
		/// <param name="tokenizerId">The tokenizer identifier.</param>
		/// <returns>The tokenizer.</returns>
		Tokenizer<TModel> GetTokenizer<TModel>(AttributeFriendlyGuid tokenizerId);

		/// <summary>
		/// Registers all the tokenizers in a given assembly decorated with
		/// <see cref="AssemblyTokenizerAttribute"/> and creates their corresponding
		/// pack rats.
		/// </summary>
		/// <param name="assembly">The assembly to reflect.</param>
		void RegisterTokenizers(Assembly assembly);

		/// <summary>
		/// Defines a trait: the question a trait identifier asks, and the schema of its answer.
		/// </summary>
		/// <remarks>
		/// A trait identifier is bound to its schema forever. Redefining one throws, because
		/// changing the schema of an answer is asking a different question, and a different
		/// question needs a different identifier.
		/// </remarks>
		/// <param name="trait">The trait.</param>
		void DefineTrait(Trait trait);

		/// <summary>
		/// Returns the <see cref="Trait"/> for a given trait identifier.
		/// </summary>
		/// <param name="traitId">The trait identifier.</param>
		/// <returns>The trait.</returns>
		Trait GetTrait(AttributeFriendlyGuid traitId);

		bool IsTraitDefined(AttributeFriendlyGuid traitId);

		/// <summary>
		/// Packs a model using the specified pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		void PackModel<M>(BitStream stream, M model, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Unpacks a model using the specified pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The model.</returns>
		M UnpackModel<M>(BitStream stream, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Packs a model using the specified pack rat.
		/// </summary>
		/// <param name="stream">The bit stream.</param>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		void PackModel(BitStream stream, object model, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Unpacks a model using the specified pack rat.
		/// </summary>
		/// <param name="stream">The bit stream.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The model.</returns>
		object UnpackModel(BitStream stream, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Packs a nullable model using the specified pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <param name="byteAligned">Controls the packing size of the null marker.</param>
		void PackNullableModel<M>(
			BitStream stream,
			M model,
			AttributeFriendlyGuid schemaId,
			ByteAligned byteAligned
		);

		/// <summary>
		/// Unpacks a nullable model using the specified pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <param name="byteAligned">Controls the packing size of the null marker.</param>
		/// <returns>The model.</returns>
		[return: MaybeNull] M UnpackNullableModel<M>(BitStream stream, AttributeFriendlyGuid schemaId, ByteAligned byteAligned);

		/// <summary>
		/// Packs a list using the specified list element pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="list">The list.</param>
		/// <param name="elementSchemaId">The element schema identifier.</param>
		/// <param name="allowNullLists">Whether or not null lists are allowed.</param>
		/// <param name="allowNullElements">Whether or not null elements are allowed in the list.</param>
		/// <param name="byteAligned">Controls the packing size of the null markers.</param>
		void PackList<M>(
				BitStream stream,
				IList<M> list,
				AttributeFriendlyGuid elementSchemaId,
				bool allowNullLists,
				bool allowNullElements,
				ByteAligned byteAligned
			);

		/// <summary>
		/// Unpacks a list using the specified list element pack rat.
		/// </summary>
		/// <typeparam name="M"></typeparam>
		/// <param name="stream">The bit stream.</param>
		/// <param name="elementSchemaId">The element schema identifier.</param>
		/// <param name="allowNullLists">Whether or not null lists are allowed.</param>
		/// <param name="allowNullElements">Whether or not null elements are allowed in the list.</param>
		/// <param name="byteAligned">Controls the packing size of the null markers.</param>
		/// <returns>The list.</returns>
		IList<M>? UnpackList<M>(
			BitStream stream,
			AttributeFriendlyGuid elementSchemaId,
			bool allowNullLists,
			bool allowNullElements,
			ByteAligned byteAligned
		);

		/// <summary>
		/// Packs a model into a standalone <see cref="Code"/> using the <see cref="PackRat{M}"/>
		/// registered for the provided schema.
		/// </summary>
		/// <remarks>
		/// This is the same operation as
		/// <see cref="PackModel{M}(BitStream, M, AttributeFriendlyGuid)"/>, differing only in
		/// where the bits are written.
		/// </remarks>
		/// <typeparam name="M">The model type.</typeparam>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The code.</returns>
		Code PackModel<M>(M model, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Unpacks a model from a standalone <see cref="Code"/> using the
		/// <see cref="PackRat{M}"/> registered for the provided schema.
		/// </summary>
		/// <typeparam name="M">The model type.</typeparam>
		/// <param name="code">The packed model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The model.</returns>
		/// <exception cref="System.IO.EndOfStreamException">
		/// The decoder reads or aligns past <see cref="Code.Length"/>.
		/// </exception>
		M UnpackModel<M>(Code code, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Packs a model into a <see cref="Datum"/>: its code, paired with the schema identifier
		/// under which that code is to be read.
		/// </summary>
		/// <typeparam name="M">The model type.</typeparam>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The datum.</returns>
		/// <summary>
		/// Packs a model of a type not known at compile time into a standalone <see cref="Code"/>.
		/// </summary>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The code.</returns>
		Code PackModel(object model, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Unpacks a model of a type not known at compile time from a standalone
		/// <see cref="Code"/>.
		/// </summary>
		/// <param name="code">The packed model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The model.</returns>
		/// <exception cref="System.IO.EndOfStreamException">
		/// The decoder reads or aligns past <see cref="Code.Length"/>.
		/// </exception>
		object UnpackModel(Code code, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Packs a model into a <see cref="Datum"/>: its code, paired with the schema identifier
		/// under which that code is to be read.
		/// </summary>
		/// <remarks>
		/// The pack itself is weakly typed, mirroring <see cref="Datum.Unpack{M}"/>: a caller
		/// holding a model as <see cref="object"/>, which is the ordinary case when packing
		/// whatever arrived, can pack it without naming its type.
		/// </remarks>
		/// <typeparam name="M">The type the caller happens to hold the model as.</typeparam>
		/// <param name="model">The model.</param>
		/// <param name="schemaId">The schema identifier.</param>
		/// <returns>The datum.</returns>
		Datum PackDatum<M>(M model, AttributeFriendlyGuid schemaId);

		/// <summary>
		/// Stores a <see cref="Code"/> to an array of bytes. The resulting byte array will include
		/// a prefix that encodes the length of the code so that this method can be used in tandem
		/// with <see cref="LoadCodeFromByteArray(IPiedPiper, byte[])"/> to roundtrip codes.
		/// </summary>
		/// <param name="code">The codes to save.</param>
		/// <returns>The byte array.</returns>
		byte[] SaveCodeToByteArray(Code code);

		/// <summary>
		/// Load a <see cref="Code"/> from an array of bytes. This method can be used to
		/// in tandem with <see cref="SaveCodeToByteArray(IPiedPiper, Code)"/> to roundtrip codes.
		/// </summary>
		/// <param name="byteArray">The byte array to load.</param>
		/// <returns>The code.</returns>
		Code LoadCodeFromByteArray(byte[] byteArray);

		/// <summary>
		/// Saves a <see cref="Datum"/> to a standalone <c>.datum</c> file: its schema identifier,
		/// the exact bit length of its code, and the code itself, with no added file-level header.
		/// </summary>
		/// <param name="path">The path of the file to write.</param>
		/// <param name="datum">The datum to save.</param>
		void SaveDatumToFile(string path, Datum datum);

		/// <summary>
		/// Loads a <see cref="Datum"/> previously saved by
		/// <see cref="SaveDatumToFile(string, Datum)"/>. Loading never looks up a pack rat for the
		/// datum's own schema; only <see cref="Datum.Unpack{M}(IPiedPiper)"/> does that, and only
		/// when the caller asks to interpret the result.
		/// </summary>
		/// <param name="path">The path of the file to read.</param>
		/// <returns>The datum.</returns>
		Datum LoadDatumFromFile(string path);
	}
	#endregion
}
