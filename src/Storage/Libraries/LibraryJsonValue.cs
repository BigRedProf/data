using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// A parsed value from the strict Library JSON subset.
	/// </summary>
	internal sealed class LibraryJsonValue
	{
		#region fields
		private readonly LibraryJsonKind _kind;
		private readonly bool _boolean;
		private readonly string? _string;
		private readonly IReadOnlyList<LibraryJsonValue>? _array;
		private readonly IReadOnlyDictionary<string, LibraryJsonValue>? _object;
		#endregion

		#region constructors
		private LibraryJsonValue(
			LibraryJsonKind kind,
			bool boolean,
			string? text,
			IReadOnlyList<LibraryJsonValue>? array,
			IReadOnlyDictionary<string, LibraryJsonValue>? obj
		)
		{
			_kind = kind;
			_boolean = boolean;
			_string = text;
			_array = array;
			_object = obj;
		}
		#endregion

		#region properties
		/// <summary>
		/// The JSON kind of this value.
		/// </summary>
		public LibraryJsonKind Kind
		{
			get
			{
				return _kind;
			}
		}
		#endregion

		#region functions
		/// <summary>
		/// Creates a JSON null.
		/// </summary>
		/// <returns>The null value.</returns>
		public static LibraryJsonValue Null()
		{
			return new LibraryJsonValue(LibraryJsonKind.Null, false, null, null, null);
		}

		/// <summary>
		/// Creates a JSON boolean.
		/// </summary>
		/// <param name="value">The boolean value.</param>
		/// <returns>The boolean value.</returns>
		public static LibraryJsonValue Boolean(bool value)
		{
			return new LibraryJsonValue(LibraryJsonKind.Boolean, value, null, null, null);
		}

		/// <summary>
		/// Creates a JSON string.
		/// </summary>
		/// <param name="value">The string value. Must not be null.</param>
		/// <returns>The string value.</returns>
		public static LibraryJsonValue String(string value)
		{
			if(value == null)
				throw new ArgumentNullException(nameof(value));

			return new LibraryJsonValue(LibraryJsonKind.String, false, value, null, null);
		}

		/// <summary>
		/// Creates a JSON array.
		/// </summary>
		/// <param name="items">The items. Must not be null.</param>
		/// <returns>The array value.</returns>
		public static LibraryJsonValue Array(IReadOnlyList<LibraryJsonValue> items)
		{
			if(items == null)
				throw new ArgumentNullException(nameof(items));

			return new LibraryJsonValue(LibraryJsonKind.Array, false, null, items, null);
		}

		/// <summary>
		/// Creates a JSON object.
		/// </summary>
		/// <param name="properties">The properties. Must not be null.</param>
		/// <returns>The object value.</returns>
		public static LibraryJsonValue Object(
			IReadOnlyDictionary<string, LibraryJsonValue> properties
		)
		{
			if(properties == null)
				throw new ArgumentNullException(nameof(properties));

			return new LibraryJsonValue(LibraryJsonKind.Object, false, null, null, properties);
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns the boolean payload.
		/// </summary>
		/// <returns>The boolean value.</returns>
		public bool GetBoolean()
		{
			if(_kind != LibraryJsonKind.Boolean)
			{
				throw new LibraryManifestException(
					"Expected a JSON boolean."
				);
			}

			return _boolean;
		}

		/// <summary>
		/// Returns the string payload.
		/// </summary>
		/// <returns>The string value.</returns>
		public string GetString()
		{
			if(_kind != LibraryJsonKind.String || _string == null)
			{
				throw new LibraryManifestException(
					"Expected a JSON string."
				);
			}

			return _string;
		}

		/// <summary>
		/// Returns the array payload.
		/// </summary>
		/// <returns>The array items.</returns>
		public IReadOnlyList<LibraryJsonValue> GetArray()
		{
			if(_kind != LibraryJsonKind.Array || _array == null)
			{
				throw new LibraryManifestException(
					"Expected a JSON array."
				);
			}

			return _array;
		}

		/// <summary>
		/// Returns the object payload.
		/// </summary>
		/// <returns>The object properties.</returns>
		public IReadOnlyDictionary<string, LibraryJsonValue> GetObject()
		{
			if(_kind != LibraryJsonKind.Object || _object == null)
			{
				throw new LibraryManifestException(
					"Expected a JSON object."
				);
			}

			return _object;
		}

		/// <summary>
		/// Returns true when this value is JSON null.
		/// </summary>
		/// <returns>True for null.</returns>
		public bool IsNull()
		{
			return _kind == LibraryJsonKind.Null;
		}
		#endregion
	}
}
