// <copyright file="BlobStream.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The stream of <see cref="Blob.OpenRead"/>. A read copies bytes of the blob to the buffer of the caller, and
    /// nobody gets the array of the blob. A <see cref="MemoryStream"/> over the array is not used for that reason:
    /// it writes its array to the stream that it is copied to, and a stream that changes the bytes that it is
    /// given to write would change the blob.
    /// </summary>
    internal sealed class BlobStream : Stream
    {
        private readonly byte[] bytes;

        private long position;

        private bool isDisposed;

        internal BlobStream(byte[] bytes) => this.bytes = bytes;

        /// <inheritdoc/>
        public override bool CanRead => !this.isDisposed;

        /// <inheritdoc/>
        public override bool CanSeek => !this.isDisposed;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length
        {
            get
            {
                this.AssertNotDisposed();
                return this.bytes.Length;
            }
        }

        /// <inheritdoc/>
        public override long Position
        {
            get
            {
                this.AssertNotDisposed();
                return this.position;
            }

            set
            {
                this.AssertNotDisposed();

                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The position in a stream is 0 or more.");
                }

                this.position = value;
            }
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset in the buffer is 0 or more.");
            }

            if (count < 0 || count > buffer.Length - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, $"The count is 0 or more, and the buffer of {buffer.Length} bytes has room for it from the offset {offset}.");
            }

            return this.ReadBytes(buffer.AsSpan(offset, count));
        }

#if !NETSTANDARD2_0
        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => this.ReadBytes(buffer);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            cancellationToken.IsCancellationRequested
                ? new ValueTask<int>(Task.FromCanceled<int>(cancellationToken))
                : new ValueTask<int>(this.ReadBytes(buffer.Span));
#endif

        /// <inheritdoc/>
        public override int ReadByte()
        {
            this.AssertNotDisposed();

            return this.position < this.bytes.Length ? this.bytes[this.position++] : -1;
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            cancellationToken.IsCancellationRequested
                ? Task.FromCanceled<int>(cancellationToken)
                : Task.FromResult(this.Read(buffer, offset, count));

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
        {
            this.AssertNotDisposed();

            long from;
            switch (origin)
            {
                case SeekOrigin.Begin:
                    from = 0;
                    break;

                case SeekOrigin.Current:
                    from = this.position;
                    break;

                case SeekOrigin.End:
                    from = this.bytes.Length;
                    break;

                default:
                    throw new ArgumentException($"The origin {origin} is not Begin, Current or End.", nameof(origin));
            }

            if (offset < -from)
            {
                throw new IOException($"The offset {offset} from {origin} is a position before the beginning of the stream.");
            }

            if (offset > long.MaxValue - from)
            {
                throw new ArgumentOutOfRangeException(nameof(offset), offset, $"The offset from {origin} is a position after the largest position of a stream.");
            }

            this.position = from + offset;

            return this.position;
        }

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException("The stream of a blob only reads: the bytes of a blob never change.");

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream of a blob only reads: the bytes of a blob never change.");

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            this.isDisposed = true;
            base.Dispose(disposing);
        }

        private int ReadBytes(Span<byte> buffer)
        {
            this.AssertNotDisposed();

            // A position after the end is allowed, as for a file: nothing is left to read there.
            var left = this.bytes.Length - this.position;
            if (left <= 0)
            {
                return 0;
            }

            var read = (int)Math.Min(buffer.Length, left);
            this.bytes.AsSpan((int)this.position, read).CopyTo(buffer);
            this.position += read;
            return read;
        }

        private void AssertNotDisposed()
        {
            if (this.isDisposed)
            {
                throw new ObjectDisposedException(nameof(BlobStream), $"The stream is closed: {nameof(Blob)}.{nameof(Blob.OpenRead)} opens another one.");
            }
        }
    }
}
