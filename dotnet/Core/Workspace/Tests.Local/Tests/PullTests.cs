// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Database.Adapters.Sql.Tracing;
    using Allors.Database.Domain;
    using Allors.Database.Services;
    using Allors.Database.Tracing;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Xunit;
    using DatabaseData = Allors.Database.Data;
    using PreparedExtents = Allors.Database.Configuration.PreparedExtents;
    using TraceX = Allors.Workspace.Domain.TraceX;

    public class PullTests : Workspace.PullTests, IClassFixture<Fixture>
    {
        public PullTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task EmptyPullWithUnknownWorkspaceName()
        {
            await this.Login("administrator");
            var workspace = ((Profile)this.Profile).CreateExclusiveWorkspace("Unknown");

            var result = await workspace.CreateSession().PullAsync();

            Assert.Empty(result.Collections);
            Assert.Empty(result.Objects);
            Assert.Empty(result.Values);
        }

        [Fact]
        public async Task PullCollectionWithClassesOutsideTheWorkspace()
        {
            var profile = (Profile)this.Profile;
            await this.Login("administrator");

            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                new TraceXBuilder(transaction).WithAllorsString("X").Build();
                new WorkspaceXObject2Builder(transaction).Build();
                transaction.Derive();
                transaction.Commit();
            }

            // The default workspace has TraceX but not WorkspaceXObject2; workspace Y and an unknown workspace have neither.
            var m = profile.Database.Services.Get<Allors.Database.Meta.MetaPopulation>();
            var extentId = Guid.NewGuid();
            var prepared = (PreparedExtents)profile.Database.Services.Get<IPreparedExtents>();
            prepared.ExtentById[extentId] = new DatabaseData.Extent(m.Object)
            {
                Predicate = new DatabaseData.Or(
                    new DatabaseData.Instanceof { ObjectType = m.TraceX },
                    new DatabaseData.Instanceof { ObjectType = m.WorkspaceXObject2 })
            };
            var pulls = new[] { new Pull { ExtentRef = extentId } };

            var result = await this.Workspace.CreateSession().PullAsync(pulls);
            Assert.IsType<TraceX>(Assert.Single(result.Collections[m.Object.PluralName]));

            foreach (var workspaceName in new[] { "Y", "Unknown" })
            {
                var excluded = await profile.CreateExclusiveWorkspace(workspaceName).CreateSession().PullAsync(pulls);
                Assert.Empty(excluded.Collections[m.Object.PluralName]);
            }
        }

        [Fact]
        public async Task SyncReadsRolesPerClass()
        {
            // The events under test are those of the SQL adapters.
            var profile = (Profile)this.Profile;
            if (profile.Database is not Allors.Database.Adapters.Sql.Database database)
            {
                return;
            }

            await this.Login("administrator");

            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                for (var i = 0; i < 100; i++)
                {
                    var y = new TraceYBuilder(transaction).WithAllorsString($"Y{i}").Build();
                    new TraceXBuilder(transaction)
                        .WithAllorsString($"X{i}")
                        .WithOne2One(y)
                        .WithMany2One(y)
                        .WithMany2Many(y)
                        .WithOne2Many(new TraceYBuilder(transaction).WithAllorsString($"Y{i}b").Build())
                        .Build();
                    new TraceZBuilder(transaction).WithAllorsString($"Z{i}").Build();
                }

                new WorkspaceXObject2Builder(transaction).Build();
                transaction.Derive();
                transaction.Commit();
            }

            var sink = new Sink();
            database.Sink = sink;

            var m = database.Services.Get<Allors.Database.Meta.MetaPopulation>();
            var meta = m.TraceX;

            // Only the TraceX holders of the mixed extent belong to the default workspace.
            var mixedExtentId = Guid.NewGuid();
            var prepared = (PreparedExtents)database.Services.Get<IPreparedExtents>();
            prepared.ExtentById[mixedExtentId] = new DatabaseData.Extent(m.Object)
            {
                Predicate = new DatabaseData.Or(
                    new DatabaseData.Instanceof { ObjectType = meta },
                    new DatabaseData.Instanceof { ObjectType = m.WorkspaceXObject2 })
            };
            var pulls = new[] { new Pull { ExtentRef = mixedExtentId }, new Pull { Extent = new Filter(this.M.TraceZ) } };

            async Task<(IEvent[] Events, TraceX[] Holders)> Pulled(IWorkspace workspace)
            {
                sink.TreeByTransaction.Clear();
                var result = await workspace.CreateSession().PullAsync(pulls);
                var holders = result.GetCollection<TraceX>(m.Object.PluralName);
                Assert.Equal(100, holders.Length);
                Assert.Equal(100, result.GetCollection<Allors.Workspace.Domain.TraceZ>().Length);
                return (sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray(), holders);
            }

            // A workspace without records of the objects reads their workspace roles per class, before and after the
            // database has cached them, and learns the objects in those roles without reading their versions one holder
            // at a time. Its pull reads no security token or revocation of a single object either.
            foreach (var workspace in new[] { this.Workspace, profile.CreateExclusiveWorkspace() })
            {
                var (events, holders) = await Pulled(workspace);
                Assert.DoesNotContain(events, v => v is SqlGetVersionsEvent or SqlGetUnitRolesEvent or SqlGetCompositeRoleEvent);
                Assert.DoesNotContain(events, v => v is SqlGetCompositesRoleEvent);

                if (workspace == this.Workspace)
                {
                    var holderIds = holders.Select(v => v.Id).ToHashSet();
                    foreach (var role in new Allors.Database.Meta.IRoleType[] { meta.SecurityTokens, meta.Revocations })
                    {
                        var batch = Assert.Single(events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>(),
                            v => v.RoleType == role && v.Associations.Any(holder => holderIds.Contains(holder.ObjectId)));
                        Assert.Equal(holderIds.Order(), batch.Associations.Select(v => v.ObjectId).Order());
                    }

                    AssertPrefetchedHolders(events, holders);
                }
            }

            // A workspace whose records are current reads no roles. Its pull prefetches only the security of the objects,
            // which the database has cached.
            var security = database.Services.Get<IPrefetchPolicyCache>().Security.Select(v => v.PropertyType).ToArray();
            Assert.DoesNotContain((await Pulled(this.Workspace)).Events, v =>
                v is SqlGetVersionsEvent or SqlGetUnitRolesEvent or SqlGetCompositeRoleEvent or SqlGetCompositesRoleEvent ||
                (v.GetType().Name.StartsWith("SqlPrefetch", StringComparison.Ordinal) &&
                 !(v is SqlPrefetchCompositeRoleRelationTableEvent one && security.Contains(one.RoleType)) &&
                 !(v is SqlPrefetchCompositesRoleRelationTableEvent many && security.Contains(many.RoleType))));

            // The second holder can still share the Many2Manies batch after it loses access to Many2One.
            long restrictedId;
            long secondId;
            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                var holders = transaction.Extent<Allors.Database.Domain.TraceX>().Take(2).ToArray();
                restrictedId = holders[0].Id;
                secondId = holders[1].Id;
                var permissions = new Permissions(transaction);
                var readMany2Manies = permissions.Get(meta, meta.Many2Manies, Operations.Read);
                holders[0].AddRevocation(new RevocationBuilder(transaction).WithDeniedPermission(readMany2Manies).Build());
                var readMany2One = permissions.Get(meta, meta.Many2One, Operations.Read);
                holders[1].AddRevocation(new RevocationBuilder(transaction).WithDeniedPermission(readMany2One).Build());
                transaction.Derive();
                transaction.Commit();
            }

            var restricted = await Pulled(profile.CreateExclusiveWorkspace());

            // The pull answers each holder with the access that its own revocations give.
            Assert.All(restricted.Holders, v =>
            {
                Assert.Equal(v.Id != restrictedId, v.CanReadMany2Manies);
                Assert.Equal(v.Id != secondId, v.CanReadMany2One);
            });

            AssertPrefetchedHolders(restricted.Events, restricted.Holders.Where(v => v.Id != restrictedId));
            Assert.DoesNotContain(restricted.Events.OfType<SqlGetCompositesRoleEvent>(), v =>
                v.RoleType == meta.Many2Manies && v.Strategy.ObjectId == restrictedId);

            // Workspace Y excludes all three classes. The collections keep their names and need no security prefetch.
            sink.TreeByTransaction.Clear();
            var excluded = await profile.CreateExclusiveWorkspace("Y").CreateSession().PullAsync(pulls);
            Assert.Empty(excluded.GetCollection<TraceX>(m.Object.PluralName));
            Assert.Empty(excluded.GetCollection<Allors.Workspace.Domain.TraceZ>());
            Assert.DoesNotContain(sink.Trees.SelectMany(v => Events(v.Nodes)), v =>
                v is SqlPrefetchCompositesRoleRelationTableEvent or SqlPrefetchCompositeRoleRelationTableEvent);

            void AssertPrefetchedHolders(IEvent[] events, IEnumerable<TraceX> holders)
            {
                var batch = Assert.Single(events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>(), v => v.RoleType == meta.Many2Manies);
                Assert.Equal(holders.Select(v => v.Id).Order(), batch.Associations.Select(v => v.ObjectId).Order());
                Assert.Null(batch.NestedObjectIds);

                // Roles with the same holders share a prefetch, so one statement reads the unit roles of the class.
                Assert.Single(events.OfType<SqlPrefetchUnitRolesEvent>(), v => v.Class == meta);
            }

            static IEnumerable<IEvent> Events(IEnumerable<SinkNode> nodes) => nodes.SelectMany(v => Events(v.Nodes).Prepend(v.Event));
        }

        // The Local adapter hands on the exception of the database.
        protected override void AssertRefused<TException>(Exception exception) => Assert.IsType<TException>(exception);
    }
}
