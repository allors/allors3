// <copyright file="CacheTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System;
    using System.Linq;
    using Caching;
    using Meta;
    using Moq;
    using Tracing;
    using Xunit;
    using C1 = Domain.C1;
    using C2 = Domain.C2;

    public abstract class TracingTest : IDisposable
    {
        private TestPopulation population;

        private void Init()
        {
            var database = (Database)this.CreateDatabase();
            database.Init();
            using var transaction = database.CreateTransaction();
            this.population = new TestPopulation(transaction);
            transaction.Commit();

            this.M = (MetaPopulation)database.MetaPopulation;
        }

        public MetaPopulation M { get; private set; }

        public abstract void Dispose();

        [Fact]
        public void Initial()
        {
            this.Init();
            var database = (Database)this.CreateDatabase();

            var sink = new Sink();
            database.Sink = sink;

            using var transaction = (Transaction)database.CreateTransaction();

            Assert.Empty(sink.TreeByTransaction);
        }

        [Fact]
        public void Instantiate()
        {
            this.Init();
            var database = (Database)this.CreateDatabase();

            var sink = new Sink();
            database.Sink = sink;

            using var transaction = (Transaction)database.CreateTransaction();

            var c1 = (C1)transaction.Instantiate(this.population.C1A);

            var transactionSink = sink.TreeByTransaction[transaction];

            Assert.Equal(1, transactionSink.Nodes.Count);
            Assert.Equal(typeof(SqlInstantiateObjectEvent), transactionSink.Nodes[0].Event.GetType());
            Assert.Empty(transactionSink.Nodes[0].Nodes);
        }

        [Fact]
        public void Prefetch()
        {
            this.Init();
            var database = (Database)this.CreateDatabase();

            var sink = new Sink();
            database.Sink = sink;

            using var transaction = (Transaction)database.CreateTransaction();

            var c1b = (C1)transaction.Instantiate(this.population.C1B);

            var transactionSink = sink.TreeByTransaction[transaction];
            transactionSink.Clear();

            var prefetchPolicy = new PrefetchPolicyBuilder()
                .WithRule(this.M.C1.C1C2one2one)
                .Build();

            transaction.Prefetch(prefetchPolicy, c1b);

            var events = transactionSink.Nodes;
            Assert.Equal(2, events.Count);
            Assert.Equal(typeof(SqlPrefetchCompositeRoleObjectTableEvent), events[0].Event.GetType());
            Assert.Empty(events[0].Nodes);
            Assert.Equal(typeof(SqlInstantiateReferencesEvent), events[1].Event.GetType());
            Assert.Empty(events[1].Nodes);

            transactionSink.Clear();

            var c2b = c1b.C1C2one2one;

            Assert.Empty(transactionSink.Nodes);

            // A composite role in each of the four ways in which the SQL adapters store one: to-one and to-many,
            // in a column of a class table and in a relation table.
            var roleTypes = new IRoleType[]
            {
                this.M.C1.C1C2one2one,
                this.M.C1.I12C2one2one,
                this.M.C1.C1C2one2manies,
                this.M.C1.C1C2many2manies,
            };

            foreach (var roleType in roleTypes)
            {
                // The database that creates the objects knows their classes.
                var creator = (Database)this.CreateDatabase();

                var c1Ids = new long[2];
                using (var setup = creator.CreateTransaction())
                {
                    for (var i = 0; i < c1Ids.Length; i++)
                    {
                        var setupC1 = C1.Create(setup);
                        var setupC2 = C2.Create(setup);
                        if (roleType.IsOne)
                        {
                            setupC1.Strategy.SetCompositeRole(roleType, setupC2);
                        }
                        else
                        {
                            setupC1.Strategy.AddCompositesRole(roleType, setupC2);
                        }

                        c1Ids[i] = setupC1.Id;
                    }

                    setup.Commit();
                }

                // A database of its own for each role type and each state of its cache, so that no reference is left
                // of an earlier case: a database that does not know the classes of the role objects, and the one
                // that does.
                foreach (var cachedDatabase in new[] { (Database)this.CreateDatabase(), creator })
                {
                    var cachedSink = new Sink();
                    cachedDatabase.Sink = cachedSink;

                    // An earlier transaction asks for the roles, so that the cache of the database holds them.
                    using (var earlier = cachedDatabase.CreateTransaction())
                    {
                        foreach (var c1 in earlier.Instantiate(c1Ids))
                        {
                            Assert.True(c1.Strategy.ExistRole(roleType));
                        }
                    }

                    var connection = new RecordingConnection(cachedDatabase.ConnectionFactory.Create());
                    using var cachedTransaction = (Transaction)cachedDatabase.CreateTransaction(connection);

                    var c1s = cachedTransaction.Instantiate(c1Ids);

                    var cachedTransactionSink = cachedSink.TreeByTransaction[cachedTransaction];
                    cachedTransactionSink.Clear();
                    connection.ExecutedCommands.Clear();

                    cachedTransaction.Prefetch(new PrefetchPolicyBuilder().WithRule(roleType).Build(), c1s);

                    // The prefetch loads the references of the roles that the cache holds, in one command.
                    var cachedEvents = cachedTransactionSink.Nodes;
                    Assert.Equal(2, cachedEvents.Count);
                    Assert.Equal(typeof(SqlInstantiateReferencesEvent), cachedEvents[1].Event.GetType());
                    Assert.Equal(cachedDatabase.Mapping.ProcedureNameForInstantiate, Assert.Single(connection.ExecutedCommands));

                    cachedTransactionSink.Clear();
                    connection.ExecutedCommands.Clear();

                    foreach (var c1 in c1s)
                    {
                        if (roleType.IsOne)
                        {
                            Assert.NotNull(c1.Strategy.GetCompositeRole(roleType));
                        }
                        else
                        {
                            Assert.Single(c1.Strategy.GetCompositesRole<C2>(roleType));
                        }
                    }

                    // Reading the roles therefore issues no database command.
                    Assert.Empty(cachedTransactionSink.Nodes);
                    Assert.Empty(connection.ExecutedCommands);
                }

                if (roleType.IsMany)
                {
                    var cacheFactory = new DefaultCacheFactory { ExcludedClasses = new IClass[] { this.M.C1 } };
                    var excludedDatabase = (Database)this.CreateDatabase(cacheFactory);
                    var connection = new RecordingConnection(excludedDatabase.ConnectionFactory.Create());
                    using var local = excludedDatabase.CreateTransaction(connection);
                    var holder = (C1)local.Instantiate(c1Ids[0]);
                    Assert.True(holder.Strategy.ExistRole(roleType));
                    holder.C1AllorsString = "changed";

                    // Flush the scalar before measuring the prefetch. The strategy still holds the to-many role.
                    local.Prefetch(new PrefetchPolicyBuilder().Build(), holder);
                    connection.ExecutedCommands.Clear();

                    var policy = new PrefetchPolicyBuilder().WithRule(roleType).Build();
                    local.Prefetch(policy, holder);
                    Assert.Equal(excludedDatabase.Mapping.ProcedureNameForInstantiate, Assert.Single(connection.ExecutedCommands));

                    connection.ExecutedCommands.Clear();
                    Assert.Single(holder.Strategy.GetCompositesRole<C2>(roleType));
                    local.Prefetch(policy, holder);
                    Assert.Empty(connection.ExecutedCommands);
                }
            }
        }

        [Fact]
        public void PrefetchRolesForClassExcludedFromCache()
        {
            this.Init();
            var database = (Database)this.CreateDatabase(new DefaultCacheFactory { ExcludedClasses = new IClass[] { this.M.C1 } });
            var sink = new Sink();
            database.Sink = sink;

            using var transaction = database.CreateTransaction();
            var empty = C1.Instantiate(transaction, this.population.C1A.Id);
            var populated = C1.Instantiate(transaction, this.population.C1B.Id);
            var policy = new PrefetchPolicyBuilder()
                .WithRule(this.M.C1.C1AllorsInteger)
                .WithRule(this.M.C1.C1C2one2one)
                .WithRule(this.M.C1.I12C2one2one)
                .WithRule(this.M.C1.C1C2one2manies)
                .WithRule(this.M.C1.C1C2many2manies)
                .Build();
            transaction.Prefetch(policy, empty, populated);

            var trace = sink.TreeByTransaction[transaction];
            trace.Clear();
            Assert.Null(empty.C1AllorsInteger);
            Assert.Equal(1, populated.C1AllorsInteger);
            Assert.Null(empty.C1C2one2one);
            Assert.Equal(this.population.C2B.Id, populated.C1C2one2one.Id);
            Assert.Null(empty.I12C2one2one);
            Assert.Equal(this.population.C2B.Id, populated.I12C2one2one.Id);
            Assert.Empty(empty.C1C2one2manies);
            Assert.Equal(this.population.C2B.Id, Assert.Single(populated.C1C2one2manies).Id);
            Assert.Empty(empty.C1C2many2manies);
            Assert.Equal(this.population.C2B.Id, Assert.Single(populated.C1C2many2manies).Id);
            Assert.Empty(trace.Nodes);

            using var otherTransaction = database.CreateTransaction();
            var other = C1.Instantiate(otherTransaction, empty.Id);
            var otherTrace = sink.TreeByTransaction[otherTransaction];
            otherTrace.Clear();
            Assert.Empty(other.C1C2one2manies);
            Assert.Single(otherTrace.Nodes, v => v.Event is SqlGetCompositesRoleEvent);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PrefetchByIdReleasesUninstantiatedOwners(bool commit)
        {
            this.Init();
            var database = (Database)this.CreateDatabase(new DefaultCacheFactory { ExcludedClasses = new IClass[] { this.M.C1 } });
            var sink = new Sink();
            database.Sink = sink;

            using var transaction = database.CreateTransaction();
            var emptyId = this.population.C1A.Id;
            var policy = new PrefetchPolicyBuilder()
                .WithRule(this.M.C1.C1AllorsInteger)
                .WithRule(this.M.C1.I12C2one2one)
                .WithRule(this.M.C1.C1C2one2manies)
                .WithRule(this.M.C1.C1C2many2manies)
                .Build();
            transaction.Prefetch(policy, new[] { emptyId, this.population.C1B.Id });

            var empty = C1.Instantiate(transaction, emptyId);
            var trace = sink.TreeByTransaction[transaction];
            trace.Clear();
            Assert.Null(empty.C1AllorsInteger);
            Assert.Null(empty.I12C2one2one);
            Assert.Empty(empty.C1C2one2manies);
            Assert.Empty(empty.C1C2many2manies);
            Assert.Empty(trace.Nodes);

            if (commit)
            {
                transaction.Commit();
            }
            else
            {
                transaction.Rollback();
            }

            trace.Clear();
            _ = empty.Strategy.ObjectVersion;
            var versions = Assert.IsType<SqlGetVersionsEvent>(Assert.Single(trace.Nodes).Event);
            Assert.Equal(emptyId, Assert.Single(versions.References).ObjectId);
        }

        [Fact]
        public void PrefetchUsesModifiedCompositesRole()
        {
            this.Init();
            var database = (Database)this.CreateDatabase();

            long c1Id;
            long c2bId;
            using (var setup = database.CreateTransaction())
            {
                var setupC1 = C1.Create(setup);
                var setupC2a = C2.Create(setup);
                var setupC2b = C2.Create(setup);
                var setupC2x = C2.Create(setup);
                setupC1.AddC1C2one2many(setupC2a);    // committed: c1 -> [c2a]
                setupC2b.AddC2C2one2many(setupC2x);   // committed nested: c2b -> [c2x]
                setup.Commit();
                c1Id = setupC1.Id;
                c2bId = setupC2b.Id;
            }

            var sink = new Sink();
            database.Sink = sink;

            using var transaction = (Transaction)database.CreateTransaction();

            var c1 = (C1)transaction.Instantiate(c1Id);
            var c2b = (C2)transaction.Instantiate(c2bId);

            // Modify (uncommitted): c1 -> [c2a, c2b].
            c1.AddC1C2one2many(c2b);

            var nestedPolicy = new PrefetchPolicyBuilder().WithRule(this.M.C2.C2C2one2manies).Build();
            var prefetchPolicy = new PrefetchPolicyBuilder().WithRule(this.M.C1.C1C2one2manies, nestedPolicy).Build();
            transaction.Prefetch(prefetchPolicy, c1);

            var transactionSink = sink.TreeByTransaction[transaction];
            transactionSink.Clear();

            // c2b was added to c1's composites role in-memory; the prefetch must include it in the
            // transitive prefetch, so reading its nested role issues no database command.
            _ = c2b.C2C2one2manies.ToArray();

            Assert.Empty(transactionSink.Nodes);
        }

        [Fact]
        public void InstanceOfExtentTypeUsesOneConditionPerClass()
        {
            this.Init();
            var database = (Database)this.CreateDatabase();
            var connection = database.ConnectionFactory.Create();
            var observed = new Mock<IConnection>();
            string statement = null;
            observed.Setup(v => v.CreateCommand()).Returns(() =>
            {
                var command = connection.CreateCommand();
                var query = new Mock<ICommand>();
                query.SetupProperty(v => v.CommandText);
                query.Setup(v => v.AddInParameter(It.IsAny<string>(), It.IsAny<object>())).Callback<string, object>(command.AddInParameter);
                query.Setup(v => v.ExecuteReader()).Returns(() =>
                {
                    statement = query.Object.CommandText;
                    command.CommandText = statement;
                    return command.ExecuteReader();
                });
                query.Setup(v => v.Dispose()).Callback(command.Dispose);
                return query.Object;
            });
            observed.Setup(v => v.Rollback()).Callback(connection.Rollback);

            using var transaction = database.CreateTransaction(observed.Object);
            var type = this.M.S1234;
            var classes = type.DatabaseClasses.Count();
            Assert.True(classes > 2);
            var all = transaction.Extent(type).Count;
            Assert.True(all > 0);
            var parameterPrefix = string.Format(database.Mapping.ParamInvocationFormat, "p");
            int ParameterOccurrences() => statement.Split(parameterPrefix).Length - 1;
            var plainParameters = ParameterOccurrences();

            // A missing object in a comparison of the object itself gives Not(Instanceof(type)).
            // Each branch of the interface extent needs at most one extra condition, even under another Not.
            foreach (var negate in new[] { false, true })
            {
                var extent = transaction.Extent(type);
                var filter = negate ? extent.Filter.AddNot() : extent.Filter;
                filter.AddNot().AddInstanceof(type);
                Assert.Equal(negate ? all : 0, extent.Count);
                Assert.InRange(ParameterOccurrences(), 0, plainParameters + classes);
            }
        }

        protected abstract IDatabase CreateDatabase();

        protected abstract IDatabase CreateDatabase(ICacheFactory cacheFactory);
    }
}
