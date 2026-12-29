using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// Packs one model independently and appends its exact Code.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	internal sealed class Scribe<T> : IScribe<T>
	{
		#region fields
		private readonly ILog _log;
		private readonly ILogWriter _writer;
		private readonly PackRat<T> _packRat;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a scribe over a borrowed writer.
		/// </summary>
		/// <param name="log">The Story's log handle. Must not be null.</param>
		/// <param name="writer">The borrowed writer. Must not be null.</param>
		/// <param name="packRat">The resolved PackRat. Must not be null.</param>
		public Scribe(
			ILog log,
			ILogWriter writer,
			PackRat<T> packRat
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(writer == null)
				throw new ArgumentNullException(nameof(writer));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			_log = log;
			_writer = writer;
			_packRat = packRat;
		}
		#endregion

		#region IScribe methods
		/// <inheritdoc/>
		public ValueTask<long> ScribbleAsync(
			T model,
			CancellationToken cancellationToken = default
		)
		{
			Code packed = PackScribble(model);
			return _writer.AppendAsync(packed, cancellationToken);
		}

		/// <inheritdoc/>
		public ValueTask<long> ScribbleAsync(
			long expectedBitOffset,
			T model,
			CancellationToken cancellationToken = default
		)
		{
			Code packed = PackScribble(model);
			return _writer.AppendAsync(
				expectedBitOffset,
				packed,
				cancellationToken
			);
		}
		#endregion

		#region private methods
		private Code PackScribble(T model)
		{
			if(!object.ReferenceEquals(_writer.Log, _log))
				throw new StoryWriterMismatchException();

			Code packed = PackModelIndependently(model);
			if(packed.Length == 0)
				throw new StoryZeroBitScribbleException();

			return packed;
		}

		private Code PackModelIndependently(T model)
		{
			MemoryStream memoryStream = new MemoryStream();
			StreamBitWriter bitWriter = new StreamBitWriter(memoryStream, leaveOpen: true);
			int bitLength;
			try
			{
				_packRat.PackModel(bitWriter, model);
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
		#endregion
	}
}
