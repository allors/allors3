// <copyright file="Snapshot.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System.Collections.Immutable;
    using Meta;

    /// <summary>
    /// The committed state of a database at one point in time. A snapshot is immutable: a commit
    /// publishes a new snapshot that shares its unchanged structure with the previous one.
    /// </summary>
    internal sealed class Snapshot
    {
        internal Snapshot(long epoch, ImmutableDictionary<long, Record> recordById, ImmutableDictionary<IClass, ImmutableSortedSet<long>> objectIdsByClass, IdSequence ids, bool servicesReady)
        {
            this.Epoch = epoch;
            this.RecordById = recordById;
            this.ObjectIdsByClass = objectIdsByClass;
            this.Ids = ids;
            this.ServicesReady = servicesReady;
        }

        /// <summary>
        /// Gets the epoch, which changes every time the database is initialised, loaded or restored. A
        /// transaction that started in an earlier epoch can not read or write until it rolls back.
        /// </summary>
        internal long Epoch { get; }

        internal ImmutableDictionary<long, Record> RecordById { get; }

        internal ImmutableDictionary<IClass, ImmutableSortedSet<long>> ObjectIdsByClass { get; }

        /// <summary>
        /// Gets the ids of the population, which all snapshots of an epoch share. A transaction takes the id
        /// of a new object from the snapshot it reads, so a transaction of a replaced population takes no id
        /// from the population that replaced it.
        /// </summary>
        internal IdSequence Ids { get; }

        /// <summary>
        /// Gets whether the database services were initialised for this population. A transaction starts or
        /// refreshes on such a snapshot without the commit lock. Otherwise a replacement is still initialising
        /// them, or they failed to initialise.
        /// </summary>
        internal bool ServicesReady { get; }

        internal static Snapshot Empty(long epoch) =>
            new Snapshot(epoch, ImmutableDictionary<long, Record>.Empty, ImmutableDictionary<IClass, ImmutableSortedSet<long>>.Empty, new IdSequence(0), true);
    }
}
