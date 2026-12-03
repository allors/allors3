// <copyright file="BlobTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Xunit;

    public class BlobTests
    {
        [Fact]
        public void ConstructFromArray()
        {
            var bytes = new byte[] { 1, 2, 3 };

            var blob = new Blob(bytes);
            bytes[0] = 9;

            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void ConstructFromNullArray()
        {
            byte[] bytes = null!;

            var exception = Assert.Throws<ArgumentNullException>(() => new Blob(bytes));

            Assert.Equal("bytes", exception.ParamName);
            Assert.Throws<ArgumentNullException>(() => new Blob(null!));
        }

        [Fact]
        public void ConstructFromSpan()
        {
            var bytes = new byte[] { 0, 1, 2, 3, 4 };

            var blob = new Blob(new ReadOnlySpan<byte>(bytes, 1, 3));
            bytes[1] = 9;

            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void ConstructFromCollectionExpression()
        {
            var blob = new Blob([1, 2, 3]);

            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void ConvertFromArray()
        {
            var bytes = new byte[] { 1, 2, 3 };

            Blob blob = bytes;
            bytes[0] = 9;

            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void ConvertFromNullArray()
        {
            byte[]? bytes = null;

            Blob? blob = bytes;

            Assert.Null(blob);
        }

        [Fact]
        public void ConvertFromArrayInAComparison()
        {
            var bytes = new byte[] { 1, 2, 3 };
            var blob = new Blob(bytes);

            // An array that is compared with a blob converts to a blob.
            Assert.Equal(bytes, blob);
            Assert.NotEqual(new byte[] { 1, 2, 4 }, blob);
            Assert.True(blob == bytes);
            Assert.True(blob.Equals(bytes));
        }

        [Fact]
        public void Length()
        {
            Assert.Equal(3, new Blob(new byte[] { 1, 2, 3 }).Length);
            Assert.Equal(0, new Blob(Array.Empty<byte>()).Length);
        }

        [Fact]
        public void Indexer()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            Assert.Equal(1, blob[0]);
            Assert.Equal(2, blob[1]);
            Assert.Equal(3, blob[2]);
        }

        [Fact]
        public void IndexerOutOfRange()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            Assert.Throws<IndexOutOfRangeException>(() => blob[-1]);
            Assert.Throws<IndexOutOfRangeException>(() => blob[3]);
        }

        [Fact]
        public void AsSpan()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            ReadOnlySpan<byte> span = blob.AsSpan();

            Assert.Equal(new byte[] { 1, 2, 3 }, span.ToArray());

            // Two spans over the same memory are equal: the blob gives its bytes, not a copy of them.
            Assert.True(span == blob.AsSpan());
        }

        [Fact]
        public void AsMemory()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            ReadOnlyMemory<byte> memory = blob.AsMemory();

            Assert.Equal(new byte[] { 1, 2, 3 }, memory.ToArray());

            // Two memories over the same bytes of one array are equal: the blob gives its bytes, not a copy of them.
            Assert.True(memory.Equals(blob.AsMemory()));
            Assert.True(memory.Span == blob.AsSpan());
        }

        [Fact]
        public void ToArray()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            var first = blob.ToArray();
            var second = blob.ToArray();
            first[0] = 9;

            Assert.NotSame(first, second);
            Assert.Equal(new byte[] { 1, 2, 3 }, second);
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void Empty()
        {
            Assert.Equal(0, Blob.Empty.Length);
            Assert.Empty(Blob.Empty.ToArray());
            Assert.True(Blob.Empty.AsSpan().IsEmpty);
            Assert.True(Blob.Empty.AsMemory().IsEmpty);
            Assert.Equal(Blob.Empty, new Blob(Array.Empty<byte>()));
            Assert.Equal(Blob.Empty, new Blob(ReadOnlySpan<byte>.Empty));
            Assert.Equal(Blob.Empty, (Blob)Array.Empty<byte>());
            Assert.NotEqual(Blob.Empty, new Blob(new byte[] { 0 }));
        }

        [Fact]
        public void EqualBytes()
        {
            var first = new Blob(new byte[] { 1, 2, 3 });
            var second = new Blob(new byte[] { 1, 2, 3 });
            var same = first;

            Assert.True(first.Equals(second));
            Assert.True(first.Equals((object)second));
            Assert.True(Equals(first, second));
            Assert.True(first == second);
            Assert.False(first != second);

            Assert.True(first.Equals(same));
            Assert.True(first == same);
            Assert.False(first != same);
        }

        [Fact]
        public void OtherBytes()
        {
            var first = new Blob(new byte[] { 1, 2, 3 });
            var second = new Blob(new byte[] { 1, 2, 4 });

            Assert.False(first.Equals(second));
            Assert.False(first.Equals((object)second));
            Assert.False(Equals(first, second));
            Assert.False(first == second);
            Assert.True(first != second);
        }

        [Fact]
        public void OtherLength()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var shorter = new Blob(new byte[] { 1, 2 });
            var longer = new Blob(new byte[] { 1, 2, 3, 0 });

            Assert.False(blob.Equals(shorter));
            Assert.False(blob == shorter);
            Assert.True(blob != shorter);

            Assert.False(blob.Equals(longer));
            Assert.False(blob == longer);
            Assert.True(blob != longer);
        }

        [Fact]
        public void EqualsNull()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            Blob? none = null;
            Blob? alsoNone = null;

            Assert.False(blob.Equals(none));
            Assert.False(blob.Equals((object?)null));
            Assert.False(blob == none);
            Assert.False(none == blob);
            Assert.True(blob != none);
            Assert.True(none != blob);

            Assert.True(none == alsoNone);
            Assert.False(none != alsoNone);

            // Empty is a value of no bytes; null is no value.
            Assert.False(Blob.Empty == none);
        }

        [Fact]
        public void EqualsAnotherType()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            Assert.False(blob.Equals((object)new byte[] { 1, 2, 3 }));
            Assert.False(blob.Equals((object)"AQID"));
        }

        [Fact]
        public void HashCodeOfEqualBytes()
        {
            var first = new Blob(new byte[] { 1, 2, 3 });
            var second = new Blob(new byte[] { 1, 2, 3 });

            Assert.Equal(first.GetHashCode(), second.GetHashCode());
            Assert.Equal(first.GetHashCode(), first.GetHashCode());
            Assert.Equal(Blob.Empty.GetHashCode(), new Blob(Array.Empty<byte>()).GetHashCode());
        }

        [Fact]
        public void HashCodeOfOtherBytes()
        {
            // The empty blob, the 256 blobs of one byte and the two orders of two bytes.
            var blobs = Enumerable.Range(0, 256).Select(v => new Blob(new[] { (byte)v }))
                .Append(Blob.Empty)
                .Append(new Blob(new byte[] { 1, 2 }))
                .Append(new Blob(new byte[] { 2, 1 }))
                .ToArray();

            var hashCodes = new HashSet<int>(blobs.Select(v => v.GetHashCode()));

            Assert.Equal(blobs.Length, hashCodes.Count);
        }

        [Fact]
        public void KeyOfADictionary()
        {
            var valueByBlob = new Dictionary<Blob, string>
            {
                [new Blob(new byte[] { 1, 2, 3 })] = "first",
                [new Blob(new byte[] { 1, 2, 4 })] = "second",
            };

            Assert.Equal("first", valueByBlob[new Blob(new byte[] { 1, 2, 3 })]);
            Assert.Equal("second", valueByBlob[new Blob(new byte[] { 1, 2, 4 })]);
            Assert.False(valueByBlob.ContainsKey(new Blob(new byte[] { 1, 2 })));
        }
    }
}
