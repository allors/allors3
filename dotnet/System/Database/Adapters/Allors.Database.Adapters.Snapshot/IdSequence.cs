// <copyright file="IdSequence.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System.Threading;

    /// <summary>
    /// The ids that one population hands out to new objects. Transactions on several threads take ids from it
    /// without a lock.
    /// </summary>
    internal sealed class IdSequence
    {
        private long last;

        internal IdSequence(long last) => this.last = last;

        /// <summary>
        /// Gets the last id that the sequence handed out, or the id that it starts after.
        /// </summary>
        internal long Last => Volatile.Read(ref this.last);

        internal long Next() => Interlocked.Increment(ref this.last);
    }
}
