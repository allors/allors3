// <copyright file="BlobMarshal.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System.Diagnostics.CodeAnalysis;

    /// <summary>
    /// Wraps an array in a <see cref="Blob"/> and reads the array of a blob, without a copy. It is for code that
    /// owns an array or that has to pass one on, such as a database adapter or a converter. The bytes of a blob
    /// never change; here, and nowhere else, that depends on the caller.
    /// </summary>
    public static class BlobMarshal
    {
        /// <summary>
        /// Wraps an array in a blob, without a copy. The caller gives the array away: changing it afterwards
        /// changes the blob for everyone who holds it.
        /// </summary>
        /// <param name="bytes">The array, which nothing changes from here on.</param>
        /// <returns>The blob with the array as its bytes, and <c>null</c> for <c>null</c>.</returns>
        [return: NotNullIfNotNull(nameof(bytes))]
        public static Blob? AsBlob(byte[]? bytes) => bytes != null ? new Blob(bytes, false) : null;

        /// <summary>
        /// The array of a blob, not a copy of it. The caller reads it, or gives it to code that only reads it,
        /// such as a database driver: changing it changes the blob for everyone who holds it.
        /// </summary>
        /// <param name="blob">The blob.</param>
        /// <returns>The array with the bytes of the blob, and <c>null</c> for <c>null</c>.</returns>
        [return: NotNullIfNotNull(nameof(blob))]
        public static byte[]? AsArray(Blob? blob) => blob?.Bytes;
    }
}
