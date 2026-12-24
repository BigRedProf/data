using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Stories;
using System;
using System.IO;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs and unpacks models independently, matching Story scribble isolation.
	/// </summary>
	internal static class ChronicleBitCodec
	{
		#region functions
		/// <summary>
		/// Packs <paramref name="model"/> with <paramref name="packRat"/> into an exact Code.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="packRat">The PackRat. Must not be null.</param>
		/// <param name="model">The model to pack.</param>
		/// <returns>The packed bits.</returns>
		public static Code PackModel<T>(
			PackRat<T> packRat,
			T model
		)
		{
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));

			MemoryStream memoryStream = new MemoryStream();
			StreamBitWriter bitWriter = new StreamBitWriter(memoryStream, leaveOpen: true);
			int bitLength;
			try
			{
				packRat.PackModel(bitWriter, model);
				bitWriter.Flush();
				bitLength = (int)bitWriter.Position;
			}
			finally
			{
				bitWriter.Dispose();
			}

			try
			{
				if(bitLength == 0)
					return new Code(0);

				byte[] packedBytes = memoryStream.ToArray();
				Code packed = new Code(packedBytes, bitLength);
				return packed;
			}
			finally
			{
				memoryStream.Dispose();
			}
		}

		/// <summary>
		/// Unpacks one model from an exact Code.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="packRat">The PackRat. Must not be null.</param>
		/// <param name="bits">The exact bits. Must not be null.</param>
		/// <returns>The unpacked model.</returns>
		public static T UnpackModel<T>(
			PackRat<T> packRat,
			Code bits
		)
		{
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			if(bits == null)
				throw new ArgumentNullException(nameof(bits));

			StoryBitBuffer buffer = new StoryBitBuffer();
			buffer.Append(bits);
			StoryBoundedBitReader bitReader = new StoryBoundedBitReader(buffer);
			try
			{
				T model = packRat.UnpackModel(bitReader);
				return model;
			}
			finally
			{
				bitReader.Dispose();
			}
		}

		/// <summary>
		/// Concatenates exact bit sequences.
		/// </summary>
		/// <param name="parts">The parts. Must not be null.</param>
		/// <returns>The concatenated bits.</returns>
		public static Code Concatenate(params Code[] parts)
		{
			if(parts == null)
				throw new ArgumentNullException(nameof(parts));

			int totalLength = 0;
			for(int i = 0; i < parts.Length; ++i)
			{
				if(parts[i] == null)
					throw new ArgumentNullException(nameof(parts));
				totalLength = checked(totalLength + parts[i].Length);
			}

			if(totalLength == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(totalLength);
			int offset = 0;
			for(int i = 0; i < parts.Length; ++i)
			{
				if(parts[i].Length == 0)
					continue;

				builder.SetRange(offset, parts[i]);
				offset += parts[i].Length;
			}

			return builder.Build();
		}
		#endregion
	}
}
