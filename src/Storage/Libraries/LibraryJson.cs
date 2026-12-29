using System;
using System.Collections.Generic;
using System.Text;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// A tiny strict RFC-8259 subset reader and writer. Supports strings, escapes,
	/// arrays, objects, booleans, and null. Numbers, comments, trailing commas,
	/// duplicate keys, and trailing content are rejected.
	/// </summary>
	internal static class LibraryJson
	{
		#region functions
		/// <summary>
		/// Parses a JSON document.
		/// </summary>
		/// <param name="json">The JSON text. Must not be null.</param>
		/// <returns>The parsed value.</returns>
		public static LibraryJsonValue Parse(string json)
		{
			if(json == null)
				throw new ArgumentNullException(nameof(json));

			LibraryJsonParser parser = new LibraryJsonParser(json);
			LibraryJsonValue value = parser.ParseDocument();
			return value;
		}

		/// <summary>
		/// Writes a JSON value with object keys in ordinal order.
		/// </summary>
		/// <param name="value">The value. Must not be null.</param>
		/// <returns>The compact JSON text.</returns>
		public static string Write(LibraryJsonValue value)
		{
			if(value == null)
				throw new ArgumentNullException(nameof(value));

			StringBuilder builder = new StringBuilder();
			WriteValue(builder, value);
			return builder.ToString();
		}
		#endregion

		#region private static methods
		private static void WriteValue(
			StringBuilder builder,
			LibraryJsonValue value
		)
		{
			if(value.Kind == LibraryJsonKind.Null)
			{
				builder.Append("null");
			}
			else if(value.Kind == LibraryJsonKind.Boolean)
			{
				if(value.GetBoolean())
					builder.Append("true");
				else
					builder.Append("false");
			}
			else if(value.Kind == LibraryJsonKind.String)
			{
				WriteString(builder, value.GetString());
			}
			else if(value.Kind == LibraryJsonKind.Array)
			{
				WriteArray(builder, value.GetArray());
			}
			else if(value.Kind == LibraryJsonKind.Object)
			{
				WriteObject(builder, value.GetObject());
			}
			else
			{
				throw new LibraryManifestException(
					"Cannot write an unknown JSON kind."
				);
			}
		}

		private static void WriteArray(
			StringBuilder builder,
			IReadOnlyList<LibraryJsonValue> items
		)
		{
			builder.Append('[');
			for(int i = 0; i < items.Count; ++i)
			{
				if(i > 0)
					builder.Append(',');
				WriteValue(builder, items[i]);
			}

			builder.Append(']');
		}

		private static void WriteObject(
			StringBuilder builder,
			IReadOnlyDictionary<string, LibraryJsonValue> properties
		)
		{
			List<string> keys = new List<string>(properties.Keys);
			keys.Sort(StringComparer.Ordinal);

			builder.Append('{');
			for(int i = 0; i < keys.Count; ++i)
			{
				if(i > 0)
					builder.Append(',');

				string key = keys[i];
				WriteString(builder, key);
				builder.Append(':');
				WriteValue(builder, properties[key]);
			}

			builder.Append('}');
		}

		private static void WriteString(
			StringBuilder builder,
			string value
		)
		{
			builder.Append('"');
			for(int i = 0; i < value.Length; ++i)
			{
				char ch = value[i];
				if(ch == '"')
					builder.Append("\\\"");
				else if(ch == '\\')
					builder.Append("\\\\");
				else if(ch == '\b')
					builder.Append("\\b");
				else if(ch == '\f')
					builder.Append("\\f");
				else if(ch == '\n')
					builder.Append("\\n");
				else if(ch == '\r')
					builder.Append("\\r");
				else if(ch == '\t')
					builder.Append("\\t");
				else if(ch < 0x20)
				{
					builder.Append("\\u");
					builder.Append(((int)ch).ToString("x4"));
				}
				else
					builder.Append(ch);
			}

			builder.Append('"');
		}
		#endregion

		#region nested types
		private sealed class LibraryJsonParser
		{
			#region fields
			private readonly string _json;
			private int _index;
			#endregion

			#region constructors
			public LibraryJsonParser(string json)
			{
				_json = json;
				_index = 0;
			}
			#endregion

			#region methods
			public LibraryJsonValue ParseDocument()
			{
				SkipWhitespace();
				LibraryJsonValue value = ParseValue();
				SkipWhitespace();
				if(_index != _json.Length)
				{
					throw new LibraryManifestException(
						"JSON document contains trailing content."
					);
				}

				return value;
			}
			#endregion

			#region private methods
			private LibraryJsonValue ParseValue()
			{
				SkipWhitespace();
				if(_index >= _json.Length)
				{
					throw new LibraryManifestException(
						"JSON document ended unexpectedly."
					);
				}

				char ch = _json[_index];
				if(ch == '{')
					return ParseObject();
				if(ch == '[')
					return ParseArray();
				if(ch == '"')
					return LibraryJsonValue.String(ParseString());
				if(ch == 't')
					return ParseLiteral("true", LibraryJsonValue.Boolean(true));
				if(ch == 'f')
					return ParseLiteral("false", LibraryJsonValue.Boolean(false));
				if(ch == 'n')
					return ParseLiteral("null", LibraryJsonValue.Null());

				throw new LibraryManifestException(
					"JSON value is malformed or uses an unsupported token."
				);
			}

			private LibraryJsonValue ParseObject()
			{
				Expect('{');
				Dictionary<string, LibraryJsonValue> properties =
					new Dictionary<string, LibraryJsonValue>(StringComparer.Ordinal);
				SkipWhitespace();
				if(TryConsume('}'))
					return LibraryJsonValue.Object(properties);

				while(true)
				{
					SkipWhitespace();
					if(_index >= _json.Length || _json[_index] != '"')
					{
						throw new LibraryManifestException(
							"JSON object keys must be strings."
						);
					}

					string key = ParseString();
					if(IsForbiddenKey(key))
					{
						throw new LibraryManifestException(
							"JSON object contains a forbidden secret or writer-token field '" + key + "'."
						);
					}

					if(properties.ContainsKey(key))
					{
						throw new LibraryManifestException(
							"JSON object contains duplicate key '" + key + "'."
						);
					}

					SkipWhitespace();
					Expect(':');
					LibraryJsonValue value = ParseValue();
					properties.Add(key, value);

					SkipWhitespace();
					if(TryConsume('}'))
						break;
					Expect(',');
					SkipWhitespace();
					if(_index < _json.Length && _json[_index] == '}')
					{
						throw new LibraryManifestException(
							"JSON object contains a trailing comma."
						);
					}
				}

				return LibraryJsonValue.Object(properties);
			}

			private LibraryJsonValue ParseArray()
			{
				Expect('[');
				List<LibraryJsonValue> items = new List<LibraryJsonValue>();
				SkipWhitespace();
				if(TryConsume(']'))
					return LibraryJsonValue.Array(items);

				while(true)
				{
					items.Add(ParseValue());
					SkipWhitespace();
					if(TryConsume(']'))
						break;
					Expect(',');
					SkipWhitespace();
					if(_index < _json.Length && _json[_index] == ']')
					{
						throw new LibraryManifestException(
							"JSON array contains a trailing comma."
						);
					}
				}

				return LibraryJsonValue.Array(items);
			}

			private string ParseString()
			{
				Expect('"');
				StringBuilder builder = new StringBuilder();
				while(_index < _json.Length)
				{
					char ch = _json[_index];
					_index++;
					if(ch == '"')
						return builder.ToString();
					if(ch == '\\')
					{
						builder.Append(ParseEscape());
						continue;
					}

					if(ch < 0x20)
					{
						throw new LibraryManifestException(
							"JSON string contains an unescaped control character."
						);
					}

					builder.Append(ch);
				}

				throw new LibraryManifestException(
					"JSON string is unterminated."
				);
			}

			private char ParseEscape()
			{
				if(_index >= _json.Length)
				{
					throw new LibraryManifestException(
						"JSON escape is unterminated."
					);
				}

				char ch = _json[_index];
				_index++;
				if(ch == '"' || ch == '\\' || ch == '/')
					return ch;
				if(ch == 'b')
					return '\b';
				if(ch == 'f')
					return '\f';
				if(ch == 'n')
					return '\n';
				if(ch == 'r')
					return '\r';
				if(ch == 't')
					return '\t';
				if(ch == 'u')
					return ParseUnicodeEscape();

				throw new LibraryManifestException(
					"JSON escape is invalid."
				);
			}

			private char ParseUnicodeEscape()
			{
				if(_index + 4 > _json.Length)
				{
					throw new LibraryManifestException(
						"JSON unicode escape is truncated."
					);
				}

				int value = 0;
				for(int i = 0; i < 4; ++i)
				{
					int digit = HexValue(_json[_index]);
					if(digit < 0)
					{
						throw new LibraryManifestException(
							"JSON unicode escape is invalid."
						);
					}

					value = (value << 4) + digit;
					_index++;
				}

				return (char)value;
			}

			private LibraryJsonValue ParseLiteral(
				string literal,
				LibraryJsonValue value
			)
			{
				if(_index + literal.Length > _json.Length)
				{
					throw new LibraryManifestException(
						"JSON literal is truncated."
					);
				}

				for(int i = 0; i < literal.Length; ++i)
				{
					if(_json[_index + i] != literal[i])
					{
						throw new LibraryManifestException(
							"JSON literal is malformed."
						);
					}
				}

				_index += literal.Length;
				return value;
			}

			private void SkipWhitespace()
			{
				while(_index < _json.Length)
				{
					char ch = _json[_index];
					if(ch == ' ' || ch == '\t' || ch == '\n' || ch == '\r')
						_index++;
					else
						break;
				}
			}

			private void Expect(char expected)
			{
				if(_index >= _json.Length || _json[_index] != expected)
				{
					throw new LibraryManifestException(
						"JSON document is missing '" + expected + "'."
					);
				}

				_index++;
			}

			private bool TryConsume(char expected)
			{
				if(_index < _json.Length && _json[_index] == expected)
				{
					_index++;
					return true;
				}

				return false;
			}

			private static int HexValue(char ch)
			{
				if(ch >= '0' && ch <= '9')
					return ch - '0';
				if(ch >= 'a' && ch <= 'f')
					return 10 + (ch - 'a');
				if(ch >= 'A' && ch <= 'F')
					return 10 + (ch - 'A');
				return -1;
			}

			private static bool IsForbiddenKey(string key)
			{
				string normalized = key.Replace("_", string.Empty).ToLowerInvariant();
				if(normalized.IndexOf("writertoken", StringComparison.Ordinal) >= 0)
					return true;
				if(normalized.IndexOf("secret", StringComparison.Ordinal) >= 0)
					return true;
				if(normalized.IndexOf("password", StringComparison.Ordinal) >= 0)
					return true;
				if(normalized.IndexOf("credential", StringComparison.Ordinal) >= 0)
					return true;
				if(normalized.IndexOf("privatekey", StringComparison.Ordinal) >= 0)
					return true;
				if(string.Equals(normalized, "token", StringComparison.Ordinal))
					return true;

				return false;
			}
			#endregion
		}
		#endregion
	}
}
