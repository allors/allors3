// <copyright file="BlobMarshalTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;
    using System.Runtime.InteropServices;
    using Xunit;

    public class BlobMarshalTests
    {
        [Fact]
        public void AsBlob()
        {
            var bytes = new byte[] { 1, 2, 3 };

            Blob blob = BlobMarshal.AsBlob(bytes);

            Assert.Equal(new Blob(new byte[] { 1, 2, 3 }), blob);
            Assert.Same(bytes, BlobMarshal.AsArray(blob));
        }

        [Fact]
        public void AsBlobOfNull()
        {
            byte[]? bytes = null;

            Blob? blob = BlobMarshal.AsBlob(bytes);

            Assert.Null(blob);
        }

        [Fact]
        public void AsBlobOfEmptyArray()
        {
            var blob = BlobMarshal.AsBlob(Array.Empty<byte>());

            Assert.Equal(Blob.Empty, blob);
        }

        [Fact]
        public void AsBlobDoesNotCopy()
        {
            var bytes = new byte[] { 1, 2, 3 };

            var blob = BlobMarshal.AsBlob(bytes);

            // The blob is the array: whoever wraps an array must not change it afterwards.
            bytes[0] = 9;
            Assert.Equal(9, blob[0]);
        }

        [Fact]
        public void AsArray()
        {
            var bytes = new byte[] { 1, 2, 3 };
            var blob = new Blob(bytes);

            byte[] array = BlobMarshal.AsArray(blob);

            Assert.Equal(new byte[] { 1, 2, 3 }, array);
            Assert.NotSame(bytes, array);
            Assert.Same(array, BlobMarshal.AsArray(blob));
        }

        [Fact]
        public void AsArrayOfNull()
        {
            Blob? blob = null;

            byte[]? array = BlobMarshal.AsArray(blob);

            Assert.Null(array);
        }

        [Fact]
        public void AsArrayOfEmpty()
        {
            Assert.Empty(BlobMarshal.AsArray(Blob.Empty));
        }

        [Fact]
        public void AsArrayIsTheArrayOfTheSpanAndOfTheMemory()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            var array = BlobMarshal.AsArray(blob);

            Assert.True(blob.AsSpan() == new ReadOnlySpan<byte>(array));
            Assert.True(MemoryMarshal.TryGetArray(blob.AsMemory(), out var segment));
            Assert.Same(array, segment.Array);
            Assert.Equal(0, segment.Offset);
            Assert.Equal(3, segment.Count);
        }
    }
}
