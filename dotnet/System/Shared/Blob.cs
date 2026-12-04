// <copyright file="Blob.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;
    using System.Buffers;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Threading;

    /// <summary>
    /// Bytes that never change: a blob can be shared without a copy. As for a string, <c>null</c> is no value,
    /// and two blobs with the same bytes are equal.
    /// </summary>
    /// <remarks>
    /// An array converts to a blob, which copies the array once. A blob does not convert to an array:
    /// <see cref="ToArray"/> gives a copy, and <see cref="AsSpan"/>, <see cref="AsMemory"/> and
    /// <see cref="OpenRead"/> read the bytes without one. <see cref="BlobMarshal"/> is for the code that has to
    /// wrap or read an array without a copy.
    /// </remarks>
    public sealed class Blob : IEquatable<Blob>
    {
        /// <summary>
        /// The blob without bytes. It is a value; <c>null</c> is no value.
        /// </summary>
        public static readonly Blob Empty = new Blob(Array.Empty<byte>(), false);

        // The hash code of the bytes, and 0 as long as it is not computed.
        private int hashCode;

        private BlobMemory? memory;

        /// <summary>
        /// Initializes a new instance of the <see cref="Blob"/> class with a copy of the bytes.
        /// </summary>
        /// <param name="bytes">The bytes, which the blob copies.</param>
        /// <exception cref="ArgumentNullException">The array is <c>null</c>.</exception>
        public Blob(byte[] bytes)
            : this(bytes, true)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Blob"/> class with a copy of the bytes.
        /// </summary>
        /// <param name="bytes">The bytes, which the blob copies.</param>
        public Blob(ReadOnlySpan<byte> bytes) => this.Bytes = bytes.ToArray();

        internal Blob(byte[] bytes, bool copy)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes), $"A blob has bytes: use null for no value, and {nameof(Blob)}.{nameof(Empty)} for a value without bytes.");
            }

            this.Bytes = copy ? (byte[])bytes.Clone() : bytes;
        }

        /// <summary>
        /// Gets the number of bytes.
        /// </summary>
        public int Length => this.Bytes.Length;

        /// <summary>
        /// Gets the array of the blob. Nothing changes it, and <see cref="BlobMarshal"/> alone gives it away.
        /// </summary>
        internal byte[] Bytes { get; }

        /// <summary>
        /// Gets the byte at an index.
        /// </summary>
        /// <param name="index">The index, from 0.</param>
        /// <exception cref="IndexOutOfRangeException">The index is not an index of the blob.</exception>
        public byte this[int index] => this.Bytes[index];

        /// <summary>
        /// Copies an array to a blob. <c>null</c> gives <c>null</c>.
        /// </summary>
        /// <param name="bytes">The bytes, which the blob copies.</param>
        [return: NotNullIfNotNull(nameof(bytes))]
        public static implicit operator Blob?(byte[]? bytes) => bytes != null ? new Blob(bytes, true) : null;

        /// <summary>
        /// Whether two blobs have the same bytes, or are both <c>null</c>.
        /// </summary>
        /// <param name="left">A blob.</param>
        /// <param name="right">Another blob.</param>
        public static bool operator ==(Blob? left, Blob? right) => left is null ? right is null : left.Equals(right);

        /// <summary>
        /// Whether two blobs have other bytes, or one of them is <c>null</c>.
        /// </summary>
        /// <param name="left">A blob.</param>
        /// <param name="right">Another blob.</param>
        public static bool operator !=(Blob? left, Blob? right) => !(left == right);

        /// <summary>
        /// The bytes, without a copy.
        /// </summary>
        /// <returns>A span over the bytes of the blob.</returns>
        public ReadOnlySpan<byte> AsSpan() => this.Bytes;

        /// <summary>
        /// The bytes, without a copy.
        /// </summary>
        /// <returns>A memory over the bytes of the blob.</returns>
        public ReadOnlyMemory<byte> AsMemory()
        {
            var manager = Volatile.Read(ref this.memory);
            if (manager == null)
            {
                var created = new BlobMemory(this.Bytes);
                manager = Interlocked.CompareExchange(ref this.memory, created, null) ?? created;
            }

            return manager.Memory;
        }

        /// <summary>
        /// Copies the bytes to a new array, which the caller owns.
        /// </summary>
        /// <returns>A copy of the bytes.</returns>
        public byte[] ToArray() => (byte[])this.Bytes.Clone();

        /// <summary>
        /// Opens a stream over the bytes, without a copy: a read copies bytes to the buffer of the reader, and
        /// nothing else is copied. Every call gives a stream of its own, at the first byte.
        /// </summary>
        /// <returns>A stream that reads and seeks, and that does not write.</returns>
        public Stream OpenRead() => new BlobStream(this.Bytes);

        /// <summary>
        /// Whether the other blob has the same bytes.
        /// </summary>
        /// <param name="other">Another blob, or <c>null</c>.</param>
        /// <returns><c>true</c> when both blobs have the same bytes in the same order.</returns>
        public bool Equals(Blob? other) => ReferenceEquals(this, other) || (!(other is null) && this.AsSpan().SequenceEqual(other.AsSpan()));

        /// <summary>
        /// Whether the object is a blob with the same bytes. An array with the same bytes is not a blob.
        /// </summary>
        /// <param name="obj">An object, or <c>null</c>.</param>
        /// <returns><c>true</c> when the object is a blob with the same bytes in the same order.</returns>
        public override bool Equals(object? obj) => this.Equals(obj as Blob);

        /// <summary>
        /// The hash code of the bytes: blobs with the same bytes have the same hash code.
        /// </summary>
        /// <returns>The hash code.</returns>
        public override int GetHashCode()
        {
            var hash = this.hashCode;
            if (hash != 0)
            {
                return hash;
            }

            // FNV-1a over all bytes. The bytes never change, so the hash code is computed once and kept; threads
            // that compute it at the same time compute the same number.
            unchecked
            {
                var fnv = 2166136261;
                foreach (var @byte in this.Bytes)
                {
                    fnv = (fnv ^ @byte) * 16777619;
                }

                hash = (int)fnv;
            }

            // 0 stands for a hash code that is not computed.
            this.hashCode = hash = hash != 0 ? hash : 1;
            return hash;
        }

        // Stream.WriteAsync can pass array-backed memory directly to a destination's Write(byte[], ...).
        // Keep the span over the original bytes and let streams that need an array copy them.
        private sealed class BlobMemory : MemoryManager<byte>
        {
            private readonly byte[] bytes;

            internal BlobMemory(byte[] bytes) => this.bytes = bytes;

            public override Span<byte> GetSpan() => this.bytes;

            public override MemoryHandle Pin(int elementIndex = 0) => this.bytes.AsMemory(elementIndex).Pin();

            // The handle returned by Pin owns the pin on the array.
            public override void Unpin() { }

            protected override void Dispose(bool disposing) { }
        }
    }
}
