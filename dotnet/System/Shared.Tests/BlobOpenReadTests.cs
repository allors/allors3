// <copyright file="BlobOpenReadTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Xunit;

    public class BlobOpenReadTests
    {
        [Fact]
        public void Read()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var buffer = new byte[4];

            using var stream = blob.OpenRead();

            Assert.True(stream.CanRead);
            Assert.True(stream.CanSeek);
            Assert.False(stream.CanWrite);
            Assert.Equal(3, stream.Length);
            Assert.Equal(0, stream.Position);

            Assert.Equal(3, stream.Read(buffer, 0, 4));

            Assert.Equal(new byte[] { 1, 2, 3, 0 }, buffer);
            Assert.Equal(3, stream.Position);
            Assert.Equal(0, stream.Read(buffer, 0, 4));
            Assert.Equal(-1, stream.ReadByte());
        }

        [Fact]
        public void ReadInParts()
        {
            var blob = new Blob(new byte[] { 1, 2, 3, 4, 5 });
            var buffer = new byte[8];

            using var stream = blob.OpenRead();

            Assert.Equal(2, stream.Read(buffer, 1, 2));
            Assert.Equal(new byte[] { 0, 1, 2, 0, 0, 0, 0, 0 }, buffer);
            Assert.Equal(2, stream.Position);

            Assert.Equal(0, stream.Read(buffer, 0, 0));
            Assert.Equal(2, stream.Position);

            // A read gives what is left when it asks for more.
            Assert.Equal(3, stream.Read(buffer, 3, 5));
            Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5, 0, 0 }, buffer);
            Assert.Equal(5, stream.Position);

            Assert.Equal(0, stream.Read(buffer, 0, 8));
        }

        [Fact]
        public void ReadByte()
        {
            var blob = new Blob(new byte[] { 1, 255 });

            using var stream = blob.OpenRead();

            Assert.Equal(1, stream.ReadByte());
            Assert.Equal(255, stream.ReadByte());
            Assert.Equal(-1, stream.ReadByte());
            Assert.Equal(2, stream.Position);
        }

        [Fact]
        public void ReadEmpty()
        {
            using var stream = Blob.Empty.OpenRead();

            Assert.Equal(0, stream.Length);
            Assert.Equal(0, stream.Read(new byte[1], 0, 1));
            Assert.Equal(-1, stream.ReadByte());
        }

        [Fact]
        public void ReadWithArgumentsOutOfRange()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var buffer = new byte[2];

            using var stream = blob.OpenRead();

            Assert.Equal("buffer", Assert.Throws<ArgumentNullException>(() => stream.Read(null!, 0, 1)).ParamName);
            Assert.Equal("offset", Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, -1, 1)).ParamName);
            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, 0, -1)).ParamName);
            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, 1, 2)).ParamName);
            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, 3, 0)).ParamName);
            Assert.Equal(0, stream.Position);

            // The arguments are checked when nothing is left to read as well.
            stream.Position = 3;
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, -1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(buffer, 1, 2));
        }

        [Fact]
        public void Seek()
        {
            var blob = new Blob(new byte[] { 1, 2, 3, 4, 5 });

            using var stream = blob.OpenRead();

            Assert.Equal(1, stream.Seek(1, SeekOrigin.Begin));
            Assert.Equal(2, stream.ReadByte());

            Assert.Equal(3, stream.Seek(1, SeekOrigin.Current));
            Assert.Equal(4, stream.ReadByte());

            Assert.Equal(4, stream.Seek(-1, SeekOrigin.End));
            Assert.Equal(5, stream.ReadByte());

            stream.Position = 2;
            Assert.Equal(2, stream.Position);
            Assert.Equal(3, stream.ReadByte());

            // A position after the end is a position at which nothing is left to read, as for a file.
            Assert.Equal(7, stream.Seek(2, SeekOrigin.End));
            Assert.Equal(7, stream.Position);
            Assert.Equal(-1, stream.ReadByte());
            Assert.Equal(0, stream.Read(new byte[1], 0, 1));
            Assert.Equal(5, stream.Length);
        }

        [Fact]
        public void SeekOutOfRange()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            using var stream = blob.OpenRead();
            stream.Position = 1;

            Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
            Assert.Throws<IOException>(() => stream.Seek(-2, SeekOrigin.Current));
            Assert.Throws<IOException>(() => stream.Seek(-4, SeekOrigin.End));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Seek(long.MaxValue, SeekOrigin.Current));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
            Assert.Equal("origin", Assert.Throws<ArgumentException>(() => stream.Seek(0, (SeekOrigin)3)).ParamName);
            Assert.Equal(1, stream.Position);
        }

        [Fact]
        public void ReadOnly()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            using var stream = blob.OpenRead();

            Assert.Throws<NotSupportedException>(() => stream.Write(new byte[] { 9 }, 0, 1));
            Assert.Throws<NotSupportedException>(() => stream.WriteByte(9));
            Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
            stream.Flush();

            Assert.Equal(3, stream.Length);
            Assert.Equal(0, stream.Position);
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void KeepsTheBytesFromTheStreamItIsCopiedTo()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var destination = new ErasingStream();

            using var stream = blob.OpenRead();
            stream.CopyTo(destination);

            Assert.Equal(3, destination.Erased);
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public async Task KeepsTheBytesFromTheStreamItIsCopiedToAsynchronously()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var destination = new ErasingStream();

            using var stream = blob.OpenRead();
            await stream.CopyToAsync(destination);

            Assert.Equal(3, destination.Erased);
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());

            await destination.WriteAsync(blob.AsMemory());

            Assert.Equal(6, destination.Erased);
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        [Fact]
        public void NotAMemoryStream()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            using var stream = blob.OpenRead();

            // A MemoryStream gives the array that it reads to the stream that it is copied or written to.
            Assert.IsNotType<MemoryStream>(stream, exactMatch: false);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DoesNotCopy(bool readAsSpan)
        {
            var blob = new Blob(new byte[1024 * 1024]);
            var buffer = new byte[blob.Length];

            var before = GC.GetAllocatedBytesForCurrentThread();

            int read;
            using (var stream = blob.OpenRead())
            {
                read = readAsSpan ? stream.Read(buffer.AsSpan()) : stream.Read(buffer, 0, buffer.Length);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(blob.Length, read);
            Assert.True(allocated < blob.Length, $"Opening and reading a blob of {blob.Length} bytes allocated {allocated} bytes.");
        }

        [Fact]
        public async Task ReadAsync()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var buffer = new byte[4];

            using var stream = blob.OpenRead();

            // The bytes are in memory: a read has its result when it returns.
            var task = stream.ReadAsync(buffer.AsMemory(0, 2));
            Assert.True(task.IsCompleted);
            Assert.Equal(2, await task);

            Assert.Equal(1, await stream.ReadAsync(buffer.AsMemory(2, 2)));
            Assert.Equal(0, await stream.ReadAsync(buffer.AsMemory()));
            Assert.Equal(new byte[] { 1, 2, 3, 0 }, buffer);
        }

        [Fact]
        public void ReadAsyncCancelled()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });
            var buffer = new byte[4];

            using var stream = blob.OpenRead();

            var task = stream.ReadAsync(buffer.AsMemory(), new CancellationToken(true));

            Assert.True(task.IsCanceled);
            Assert.Equal(0, stream.Position);
            Assert.Equal(new byte[4], buffer);
        }

        [Fact]
        public void OpenTwice()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            using var first = blob.OpenRead();
            using var second = blob.OpenRead();

            Assert.NotSame(first, second);
            Assert.Equal(1, first.ReadByte());
            Assert.Equal(2, first.ReadByte());
            Assert.Equal(1, second.ReadByte());
        }

        [Fact]
        public void Disposed()
        {
            var blob = new Blob(new byte[] { 1, 2, 3 });

            var stream = blob.OpenRead();
            stream.Dispose();
            stream.Dispose();

            Assert.False(stream.CanRead);
            Assert.False(stream.CanSeek);
            Assert.False(stream.CanWrite);
            Assert.Throws<ObjectDisposedException>(() => stream.Length);
            Assert.Throws<ObjectDisposedException>(() => stream.Position);
            Assert.Throws<ObjectDisposedException>(() => stream.Position = 0);
            Assert.Throws<ObjectDisposedException>(() => stream.Seek(0, SeekOrigin.Begin));
            Assert.Throws<ObjectDisposedException>(() => stream.Read(new byte[1], 0, 1));
            Assert.Throws<ObjectDisposedException>(() => stream.ReadByte());

            // The blob outlives its streams.
            Assert.Equal(new byte[] { 1, 2, 3 }, blob.ToArray());
        }

        /// <summary>
        /// A stream that erases the bytes that it is given to write, as a stream that transforms its input in place
        /// does. It stops a copy that does not end.
        /// </summary>
        private sealed class ErasingStream : Stream
        {
            public int Erased { get; private set; }

            public override bool CanRead => false;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
            {
                Array.Clear(buffer, offset, count);

                this.Erased += count;
                if (this.Erased > 1024)
                {
                    throw new InvalidOperationException("The stream that is copied does not end.");
                }
            }
        }
    }
}
