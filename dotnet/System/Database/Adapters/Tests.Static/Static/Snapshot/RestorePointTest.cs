// <copyright file="RestorePointTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System;
    using System.Collections.Generic;
    using Xunit;
    using C1 = Domain.C1;
    using C2 = Domain.C2;

    public class RestorePointTest : IDisposable
    {
        private readonly Profile profile = new Profile();

        public void Dispose() => this.profile.Dispose();

        [Fact]
        public void RestoreReturnsToTheCommittedStateWithTheSameIds()
        {
            foreach (var init in this.profile.Inits)
            {
                init();
                var m = this.profile.Transaction.Database.Context().M;
                var database = (Database)this.profile.Database;
                var transaction = this.profile.Transaction;

                var kept = C1.Create(transaction);
                kept.C1AllorsString = "kept";
                transaction.Commit();

                // Pending work is not part of a restore point, but the id it took is.
                var pending = C1.Create(transaction);
                var restorePoint = database.TakeRestorePoint();
                transaction.Rollback();

                var later = C1.Create(transaction);
                kept.C1AllorsString = "changed";
                transaction.Commit();

                database.Restore(restorePoint);
                transaction.Rollback();

                Assert.Equal("kept", kept.C1AllorsString);
                Assert.Null(transaction.Instantiate(later.Id));
                Assert.Null(transaction.Instantiate(pending.Id));
                Assert.Single(transaction.Extent(m.C1));

                var first = C1.Create(transaction);
                transaction.Commit();

                Assert.Equal(pending.Id + 1, first.Id);

                database.Restore(restorePoint);
                transaction.Rollback();

                var second = C1.Create(transaction);
                transaction.Commit();

                Assert.Equal(first.Id, second.Id);
                Assert.Equal("kept", kept.C1AllorsString);
                Assert.Equal(2, transaction.Extent(m.C1).Count);

                database.Restore(restorePoint);
                transaction.Rollback();
                using (var writer = database.CreateTransaction())
                {
                    var replacement = C2.Create(writer);
                    Assert.Equal(first.Id, replacement.Id);
                    writer.Commit();
                }

                transaction.Rollback();
                Assert.IsType<C2>(transaction.Instantiate(first.Id));
                Assert.Single(transaction.Extent(m.C2).ToArray());
                Assert.True(second.Strategy.IsDeleted);

                database.Restore(restorePoint);
                using (var writer = database.CreateTransaction())
                {
                    Assert.Equal(first.Id, C1.Create(writer).Id);
                    writer.Commit();
                }

                transaction.Commit();
                Assert.IsType<C1>(transaction.Instantiate(first.Id));
                Assert.Empty(transaction.Extent(m.C2));
                Assert.Equal("kept", kept.C1AllorsString);
            }
        }

        [Fact]
        public void RestoreStartsANewEpoch()
        {
            foreach (var init in this.profile.Inits)
            {
                init();
                var m = this.profile.Transaction.Database.Context().M;
                var database = (Database)this.profile.Database;
                var transaction = this.profile.Transaction;

                long unreadId;
                long unmetId;
                using (var writer = database.CreateTransaction())
                {
                    unreadId = C1.Create(writer).Id;
                    unmetId = C1.Create(writer).Id;
                    writer.Commit();
                }

                var kept = C1.Create(transaction);
                kept.C1AllorsString = "kept";
                transaction.Commit();

                // The transaction holds an object that it has not read, and an extent that it has not evaluated.
                var unread = transaction.InstantiateStrategy(unreadId);
                var extent = transaction.Extent(m.C1);
                var services = transaction.Services;

                var restorePoint = database.TakeRestorePoint();

                var pending = C1.Create(transaction);
                pending.C1AllorsString = "pending";
                var left = transaction.Extent(m.C2);
                var right = transaction.Extent(m.C2);
                Assert.Empty(left);
                Assert.Empty(right);
                var union = transaction.Union(left, right);
                database.Restore(restorePoint);

                var exception = Assert.Throws<InvalidOperationException>(() => transaction.Commit());
                Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);

                // Its population is gone: until it rolls back, the transaction neither reads nor writes.
                foreach (var use in new Action[]
                {
                    () => _ = kept.C1AllorsString,
                    () => kept.C1AllorsString = "changed",
                    () => transaction.InstantiateStrategy(unmetId),
                    () => _ = extent.Count,
                    () => _ = union.Count,
                    () => C1.Create(transaction),
                })
                {
                    exception = Assert.Throws<InvalidOperationException>(use);
                    Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);
                }

                transaction.Rollback();

                // It then reads the restored population, with services of its own for that population.
                Assert.Equal("kept", kept.C1AllorsString);
                Assert.False(unread.IsDeleted);
                Assert.Equal(3, extent.Count);
                Assert.NotSame(services, transaction.Services);

                // A rollback that stays with a population keeps the services.
                services = transaction.Services;
                transaction.Rollback();
                Assert.Same(services, transaction.Services);

                // The creation that was refused took no id.
                var fresh = C1.Create(transaction);
                fresh.C1AllorsString = "fresh";
                Assert.Equal(pending.Id, fresh.Id);
                transaction.Commit();

                // Replace the population while the filter is enumerating its input.
                var restoreDuringFilter = true;
                IEnumerable<IObject> FilterObjects()
                {
                    if (restoreDuringFilter)
                    {
                        restoreDuringFilter = false;
                        database.Restore(restorePoint);
                    }

                    yield break;
                }

                var interrupted = transaction.Extent(m.C1);
                interrupted.Filter.AddNot().AddContainedIn(m.C1.C1C1many2manies, FilterObjects());
                Assert.Throws<InvalidOperationException>(() => _ = interrupted.Count);
                transaction.Rollback();
                Assert.Equal(3, interrupted.Count);
            }
        }

        [Fact]
        public void RestorePointOfAnotherDatabaseIsRefused()
        {
            foreach (var init in this.profile.Inits)
            {
                init();
                var database = (Database)this.profile.Database;
                var other = (Database)this.profile.CreateDatabase();

                var exception = Assert.Throws<ArgumentException>(() => database.Restore(other.TakeRestorePoint()));
                Assert.Contains("another database", exception.Message, StringComparison.Ordinal);
            }
        }
    }
}
