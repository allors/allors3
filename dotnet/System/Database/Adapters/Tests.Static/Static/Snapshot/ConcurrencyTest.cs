// <copyright file="ConcurrencyTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System;
    using System.Data.Common;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Xml;
    using Adapters;
    using Meta;
    using Moq;
    using Xunit;
    using C1 = Domain.C1;

    public class ConcurrencyTest : Adapters.ConcurrencyTest
    {
        private readonly Profile profile = new Profile();

        protected override IProfile Profile => this.profile;

        public override void Dispose() => this.profile.Dispose();

        [Fact]
        public void InitOrLoadWhileATransactionHasPendingChangesFailsItsCommit()
        {
            foreach (var init in this.Inits)
            {
                init();
                var m = this.Transaction.Database.Context().M;

                var transaction = this.Transaction;
                C1.Create(transaction).C1AllorsString = "pending";

                this.Population.Init();

                var exception = Assert.Throws<InvalidOperationException>(() => transaction.Commit());
                Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);

                // Nor can it read: the population that it started from is gone.
                exception = Assert.Throws<InvalidOperationException>(() => transaction.Extent(m.C1).Count);
                Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);

                // After a rollback the transaction works on the fresh population.
                transaction.Rollback();
                C1.Create(transaction).C1AllorsString = "fresh";
                transaction.Commit();

                C1.Create(transaction).C1AllorsString = "pending";

                var stringWriter = new StringWriter();
                using (var writer = XmlWriter.Create(stringWriter))
                {
                    this.profile.CreateDatabase().Save(writer);
                }

                using (var reader = XmlReader.Create(new StringReader(stringWriter.ToString())))
                {
                    this.Population.Load(reader);
                }

                exception = Assert.Throws<InvalidOperationException>(() => transaction.Commit());
                Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);

                exception = Assert.Throws<InvalidOperationException>(() => transaction.Extent(m.C1).Count);
                Assert.Contains("initialised, loaded or restored", exception.Message, StringComparison.Ordinal);

                transaction.Rollback();

                using (var other = this.Population.CreateTransaction())
                {
                    Assert.Equal(0, other.Extent(m.C1).Count);
                }

                string PopulationXml(long id) =>
                    $"<population version=\"1\"><objects><database><ot i=\"{Guid.NewGuid():N}\">99:1</ot>" +
                    $"<ot i=\"{m.C1.Id:N}\">{id}:7</ot></database></objects><relations><database>" +
                    $"<rtu i=\"{m.C1.C1AllorsInteger.RelationType.Id:N}\"><r a=\"{id}\">42</r></rtu></database></relations></population>";

                // A load callback can wait for work on another transaction. Its committed objects and
                // its services belong to the interim population, even if it used an id in the file.
                ITransactionServices importServices = null;
                Task interimWrite = null;
                ObjectNotLoadedEventHandler duringLoad = (_, _) =>
                {
                    interimWrite = Task.Run(() =>
                    {
                        transaction.Rollback();
                        importServices = transaction.Services;
                        var interim = transaction.Create<C1>(3)[0];
                        transaction.Commit();
                        var version = interim.Strategy.ObjectVersion;
                        interim.C1AllorsInteger = 123;
                        transaction.Commit();
                        Assert.Equal(version + 1, interim.Strategy.ObjectVersion);
                    });
                    interimWrite.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                };
                this.Population.ObjectNotLoaded += duringLoad;
                try
                {
                    using var reader = XmlReader.Create(new StringReader(PopulationXml(1)));
                    this.Population.Load(reader);
                }
                finally
                {
                    this.Population.ObjectNotLoaded -= duringLoad;
                    interimWrite?.GetAwaiter().GetResult();
                }

                Assert.NotNull(importServices);
                Assert.Throws<InvalidOperationException>(() => transaction.Extent(m.C1).Count);
                transaction.Rollback();
                Assert.NotSame(importServices, transaction.Services);
                Assert.Single(transaction.Extent(m.C1));
                var loaded = (C1)transaction.Instantiate(1);
                Assert.Equal(7, loaded.Strategy.ObjectVersion);
                Assert.Equal(42, loaded.C1AllorsInteger);
                Assert.Equal(2, C1.Create(transaction).Id);
                transaction.Commit();

                // A restore supersedes an import. Neither the rest of the file nor the cleanup of
                // the interrupted load may change the restored population or its id sequence.
                var database = (Database)this.Population;
                var restorePoint = database.TakeRestorePoint();
                ObjectNotLoadedEventHandler restore = (_, _) => database.Restore(restorePoint);
                database.ObjectNotLoaded += restore;
                try
                {
                    using var reader = XmlReader.Create(new StringReader(PopulationXml(100)));
                    Assert.Throws<InvalidOperationException>(() => database.Load(reader));
                }
                finally
                {
                    database.ObjectNotLoaded -= restore;
                }

                transaction.Rollback();
                Assert.Equal(2, transaction.Extent(m.C1).Count);
                Assert.Equal(42, loaded.C1AllorsInteger);
                Assert.Equal(3, C1.Create(transaction).Id);
            }
        }

        [Fact]
        public void FailedTransactionServicesCanBeRetriedAfterRestore()
        {
            var m = new MetaBuilder().Build();
            var services = new Mock<IDomainDatabaseServices>();
            services.SetupGet(v => v.M).Returns(m);
            var starting = new DefaultDomainTransactionServices();
            var failing = new Mock<IDomainTransactionServices>();
            var recovered = new DefaultDomainTransactionServices();
            var failure = new InvalidOperationException("Transaction services are unavailable.");

            failing.Setup(v => v.OnInit(It.IsAny<ITransaction>())).Callback<ITransaction>(initialising =>
            {
                Assert.Same(failing.Object, initialising.Services);
                Assert.Empty(initialising.Extent(m.C1));
                initialising.Create(m.C1);
                throw failure;
            });
            services.SetupSequence(v => v.CreateTransactionServices())
                .Returns(starting)
                .Throws(failure)
                .Returns(failing.Object)
                .Returns(recovered);
            var database = new Database(services.Object, new Configuration { ObjectFactory = new ObjectFactory(m, typeof(C1)) });
            var transaction = database.CreateTransaction();
            var restorePoint = database.TakeRestorePoint();
            database.Restore(restorePoint);

            // Both the factory and the initialisation of its result can fail while rolling back.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                Assert.Same(failure, Assert.Throws<InvalidOperationException>(transaction.Rollback));
                Assert.Throws<InvalidOperationException>(() => transaction.Services);
                Assert.Throws<InvalidOperationException>(() => transaction.Extent(m.C1).Count);
            }

            transaction.Commit();
            Assert.Same(recovered, transaction.Services);
            Assert.Empty(transaction.Extent(m.C1));

            // Discarding a transaction after another restore requires no new services.
            database.Restore(restorePoint);
            transaction.Dispose();
            services.Verify(v => v.CreateTransactionServices(), Times.Exactly(4));
        }

        [Fact]
        public void RollbackDuringDatabaseServiceInitialisationCannotKeepTheInterimServices()
        {
            var m = new MetaBuilder().Build();
            var services = new Mock<IDatabaseServices>();
            services.Setup(v => v.CreateTransactionServices()).Returns(() => new DefaultDomainTransactionServices());
            var database = new Database(services.Object, new Configuration { ObjectFactory = new ObjectFactory(m, typeof(C1)) });
            using var transaction = database.CreateTransaction();
            var restorePoint = database.TakeRestorePoint();
            ITransactionServices interim = null;
            services.Setup(v => v.OnInit(database)).Callback(() =>
            {
                transaction.Rollback();
                interim = transaction.Services;
            });

            database.Restore(restorePoint);

            Assert.NotNull(interim);
            Assert.Throws<InvalidOperationException>(() => transaction.Extent(m.C1).Count);
            transaction.Rollback();
            Assert.NotSame(interim, transaction.Services);
            Assert.Empty(transaction.Extent(m.C1));

            var failure = new InvalidOperationException("Database services are unavailable.");
            services.Setup(v => v.OnInit(database)).Throws(failure);
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => database.Restore(restorePoint)));
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(transaction.Rollback).InnerException);
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => database.CreateTransaction()).InnerException);

            services.Setup(v => v.OnInit(database));
            database.Restore(restorePoint);
            transaction.Rollback();
            Assert.Empty(transaction.Extent(m.C1));
        }

        [Fact]
        public void StartingATransactionDuringServiceInitialisationWaitsForTheServices()
        {
            var m = new MetaBuilder().Build();
            var services = new Mock<IDomainDatabaseServices>();
            services.SetupGet(v => v.M).Returns(m);
            services.Setup(v => v.CreateTransactionServices()).Returns(() => new DefaultDomainTransactionServices());
            var database = new Database(services.Object, new Configuration { ObjectFactory = new ObjectFactory(m, typeof(C1)) });
            var restorePoint = database.TakeRestorePoint();
            var initialising = new ManualResetEventSlim();
            var initialised = new ManualResetEventSlim();
            services.Setup(v => v.OnInit(database)).Callback(() =>
            {
                // The initialiser can commit on its own thread.
                using (var initialiser = database.CreateTransaction())
                {
                    initialiser.Create(m.C1);
                    initialiser.Commit();
                }

                initialising.Set();
                initialised.Wait();
            });

            var restore = Task.Run(() => database.Restore(restorePoint));
            try
            {
                Assert.True(initialising.Wait(TimeSpan.FromSeconds(10)));

                // The restored records are published, but the database services are not ready for them yet. A
                // transaction that another thread starts meanwhile waits for them.
                var start = Task.Run(() => database.CreateTransaction());
                Assert.False(start.Wait(TimeSpan.FromMilliseconds(100)));

                initialised.Set();
                Assert.True(start.Wait(TimeSpan.FromSeconds(10)));
                using var transaction = start.Result;
                Assert.Single(transaction.Extent(m.C1));
            }
            finally
            {
                initialised.Set();
                restore.Wait(TimeSpan.FromSeconds(10));
            }
        }

        [Fact]
        public void AWriteConflictNamesTheObjectAndTheCause()
        {
            foreach (var init in this.Inits)
            {
                init();

                var changed = C1.Create(this.Transaction);
                var deleted = C1.Create(this.Transaction);
                this.Transaction.Commit();
                var version = changed.Strategy.ObjectVersion;

                using (var transaction = this.Population.CreateTransaction())
                {
                    ((C1)transaction.Instantiate(changed)).C1AllorsString = "mine";

                    using (var other = this.Population.CreateTransaction())
                    {
                        ((C1)other.Instantiate(changed)).C1AllorsString = "theirs";
                        other.Commit();
                    }

                    var exception = Assert.Throws<ConcurrencyException>(() => transaction.Commit());
                    Assert.IsAssignableFrom<DbException>(exception);
                    Assert.Equal($"Object {changed.Id} of class C1 was changed by another transaction after this transaction read it (version {version} then, {version + 1} now). Roll back and redo the work.", exception.Message);

                    transaction.Rollback();
                    ((C1)transaction.Instantiate(deleted)).C1AllorsString = "mine";

                    using (var other = this.Population.CreateTransaction())
                    {
                        other.Instantiate(deleted).Strategy.Delete();
                        other.Commit();
                    }

                    exception = Assert.Throws<ConcurrencyException>(() => transaction.Commit());
                    Assert.Equal($"Object {deleted.Id} of class C1 was deleted by another transaction after this transaction read it. Roll back and redo the work.", exception.Message);
                }
            }
        }

        [Fact]
        public void ConcurrentOneToOneAssignmentsOfTheSameRoleRemainBidirectional()
        {
            foreach (var init in this.Inits)
            {
                init();
                var association = C1.Create(this.Transaction);
                var firstRole = C1.Create(this.Transaction);
                var secondRole = C1.Create(this.Transaction);
                this.Transaction.Commit();
                var version = association.Strategy.ObjectVersion;

                // Each transaction writes its own association; the role's inverse is reconciled, not written.
                using (var first = this.Population.CreateTransaction())
                using (var second = this.Population.CreateTransaction())
                {
                    ((C1)first.Instantiate(association)).C1C1one2one = (C1)first.Instantiate(firstRole);
                    ((C1)second.Instantiate(secondRole)).C1C1one2one = (C1)second.Instantiate(firstRole);

                    first.Commit();
                    second.Commit();
                }

                this.Transaction.Rollback();
                Assert.Null(association.C1C1one2one);
                Assert.Equal(firstRole, secondRole.C1C1one2one);
                Assert.Equal(secondRole, firstRole.C1WhereC1C1one2one);
                Assert.Equal(version + 2, association.Strategy.ObjectVersion);
            }
        }

        [Fact]
        public void ConcurrentOneToOneAssignmentsOnTheSameAssociationFailTheSecondWriter()
        {
            foreach (var init in this.Inits)
            {
                init();
                var association = C1.Create(this.Transaction);
                var firstRole = C1.Create(this.Transaction);
                var secondRole = C1.Create(this.Transaction);
                this.Transaction.Commit();
                var version = association.Strategy.ObjectVersion;

                using (var first = this.Population.CreateTransaction())
                using (var second = this.Population.CreateTransaction())
                {
                    ((C1)first.Instantiate(association)).C1C1one2one = (C1)first.Instantiate(firstRole);
                    ((C1)second.Instantiate(association)).C1C1one2one = (C1)second.Instantiate(secondRole);

                    first.Commit();
                    Assert.Throws<ConcurrencyException>(() => second.Commit());
                }

                this.Transaction.Rollback();
                Assert.Equal(firstRole, association.C1C1one2one);
                Assert.Equal(association, firstRole.C1WhereC1C1one2one);
                Assert.Null(secondRole.C1WhereC1C1one2one);
                Assert.Equal(version + 1, association.Strategy.ObjectVersion);
            }
        }

        [Fact]
        public void ConcurrentManyToOneAssignmentsKeepBothAssociations()
        {
            foreach (var init in this.Inits)
            {
                init();
                var firstAssociation = C1.Create(this.Transaction);
                var secondAssociation = C1.Create(this.Transaction);
                var role = C1.Create(this.Transaction);
                this.Transaction.Commit();

                using (var first = this.Population.CreateTransaction())
                using (var second = this.Population.CreateTransaction())
                {
                    ((C1)first.Instantiate(firstAssociation)).C1C1many2one = (C1)first.Instantiate(role);
                    ((C1)second.Instantiate(secondAssociation)).C1C1many2one = (C1)second.Instantiate(role);
                    first.Commit();
                    second.Commit();
                }

                this.Transaction.Rollback();
                Assert.Equal(role, firstAssociation.C1C1many2one);
                Assert.Equal(role, secondAssociation.C1C1many2one);
                Assert.Contains(firstAssociation, role.C1sWhereC1C1many2one);
                Assert.Contains(secondAssociation, role.C1sWhereC1C1many2one);
            }
        }

        [Fact]
        public void ConcurrentAssociationChangePreservesCommittedRoles()
        {
            foreach (var init in this.Inits)
            {
                init();
                var association = C1.Create(this.Transaction);
                var role = C1.Create(this.Transaction);
                role.C1AllorsString = "before";
                this.Transaction.Commit();
                var version = role.Strategy.ObjectVersion;

                using (var first = this.Population.CreateTransaction())
                using (var second = this.Population.CreateTransaction())
                {
                    ((C1)first.Instantiate(role)).C1AllorsString = "after";
                    ((C1)second.Instantiate(association)).C1C1many2one = (C1)second.Instantiate(role);
                    first.Commit();
                    second.Commit();
                }

                this.Transaction.Rollback();
                Assert.Equal("after", role.C1AllorsString);
                Assert.Equal(version + 1, role.Strategy.ObjectVersion);
                Assert.Equal(association, Assert.Single(role.C1sWhereC1C1many2one));
            }
        }

        [Fact]
        public void DeletionRemovesRelationsCommittedAfterTheTransactionStarted()
        {
            foreach (var init in this.Inits)
            {
                init();
                var association = C1.Create(this.Transaction);
                var role = C1.Create(this.Transaction);
                this.Transaction.Commit();

                using (var deleter = this.Population.CreateTransaction())
                using (var changer = this.Population.CreateTransaction())
                {
                    ((C1)changer.Instantiate(association)).AddC1C1many2many((C1)changer.Instantiate(role));
                    changer.Commit();
                    deleter.Instantiate(role).Strategy.Delete();
                    deleter.Commit();
                }

                this.Transaction.Rollback();
                Assert.Null(this.Transaction.Instantiate(role.Id));
                Assert.False(association.ExistC1C1many2manies);
                Assert.Empty(association.C1C1many2manies);
            }
        }
    }
}
