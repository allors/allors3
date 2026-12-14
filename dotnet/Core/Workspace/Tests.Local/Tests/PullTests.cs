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
                Assert.False(excluded.Collections.ContainsKey(m.Object.PluralName));
            }
        }

        [Fact]
        public async Task ForwardSelectReadsSourceSecurityInABatch()
        {
            var profile = (Profile)this.Profile;
            if (profile.Database is not Allors.Database.Adapters.Sql.Database database)
            {
                return;
            }

            await this.Login("administrator");
            long targetId;
            long[] sourceIds;
            long endId;
            long[] stepIds;
            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                var target = new TraceYBuilder(transaction).Build();
                targetId = target.Id;

                // The second step of a select starts from the objects that its first step reaches.
                var end = new TraceZBuilder(transaction).Build();
                endId = end.Id;
                var steps = new[] { new TraceYBuilder(transaction).WithMany2One(end).Build(), new TraceYBuilder(transaction).WithMany2One(end).Build() };
                stepIds = steps.Select(v => v.Id).ToArray();

                sourceIds = new[]
                {
                    new TraceXBuilder(transaction).WithMany2One(target).WithOne2One(steps[0]).Build().Id,
                    new TraceXBuilder(transaction).WithMany2One(target).WithOne2One(steps[1]).Build().Id,
                };
                transaction.Derive();
                transaction.Commit();
            }

            var sink = new Sink();
            database.Sink = sink;
            var result = await this.Workspace.CreateSession().PullAsync(new Pull
            {
                Extent = new Filter(this.M.TraceX),
                Results = new[] { new Result { Name = "Targets", Select = new Select(this.M.TraceX.Many2One) } },
            });
            Assert.Equal(targetId, Assert.Single(result.Collections["Targets"]).Id);

            var events = sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray();
            var meta = database.Services.Get<Allors.Database.Meta.MetaPopulation>().TraceX;
            foreach (var role in new Allors.Database.Meta.IRoleType[] { meta.SecurityTokens, meta.Revocations })
            {
                Assert.DoesNotContain(events.OfType<SqlGetCompositesRoleEvent>(), v => v.RoleType == role && sourceIds.Contains(v.Strategy.ObjectId));
                var batch = Assert.Single(events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>(),
                    v => v.RoleType == role && v.Associations.Any(holder => sourceIds.Contains(holder.ObjectId)));
                Assert.Equal(sourceIds.Order(), batch.Associations.Select(v => v.ObjectId).Order());
            }

            // A later step checks permission on the objects that it starts from, and reads their security in a batch too.
            sink.TreeByTransaction.Clear();
            result = await this.Workspace.CreateSession().PullAsync(new Pull
            {
                Extent = new Filter(this.M.TraceX),
                Results = new[] { new Result { Name = "Ends", Select = new Select(this.M.TraceX.One2One, this.M.TraceY.Many2One) } },
            });
            Assert.Equal(endId, Assert.Single(result.Collections["Ends"]).Id);

            events = sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray();
            foreach (var role in new Allors.Database.Meta.IRoleType[] { meta.SecurityTokens, meta.Revocations })
            {
                Assert.DoesNotContain(events.OfType<SqlGetCompositesRoleEvent>(), v => v.RoleType == role && stepIds.Contains(v.Strategy.ObjectId));
                var batch = Assert.Single(events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>(),
                    v => v.RoleType == role && v.Associations.Any(holder => stepIds.Contains(holder.ObjectId)));
                Assert.Equal(stepIds.Order(), batch.Associations.Select(v => v.ObjectId).Order());
            }

            // C2 is outside the workspace from here on. A role whose type is the interface I12 stays in the workspace for C1:
            // that of through holds the C1 object inside and the C2 object outside. Both allow the second role. Only the one
            // of a class of the workspace can supply that step of the select, whether the pull names its object or an extent.
            var m = database.Services.Get<Allors.Database.Meta.MetaPopulation>();
            profile.TakeC2OutOfTheWorkspace();
            long lastId;
            long insideId;
            long outsideId;
            long throughId;
            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                var last = new C1Builder(transaction).Build();
                lastId = last.Id;
                var next = new C1Builder(transaction).WithC1C1Many2One(last).Build();
                var inside = new C1Builder(transaction).WithI12C1Many2Many(next).Build();
                insideId = inside.Id;
                var outside = new C2Builder(transaction).WithI12C1Many2Many(next).Build();
                outsideId = outside.Id;
                throughId = new C1Builder(transaction).WithC1AllorsString("Through").WithC1I12Many2Many(inside).WithC1I12Many2Many(outside).Build().Id;
                transaction.Derive();
                transaction.Commit();
            }

            var throughOutside = new[] { new Result { Name = "ThroughOutside", Select = new Select(this.M.C1.C1I12Many2Manies, this.M.I12.I12C1Many2Manies, this.M.C1.C1C1Many2One) } };
            foreach (var pull in new[]
            {
                new Pull { ObjectId = throughId, Results = throughOutside },
                new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.C1AllorsString) { Value = "Through" } }, Results = throughOutside },
            })
            {
                sink.TreeByTransaction.Clear();
                result = await this.Workspace.CreateSession().PullAsync(pull);
                Assert.Equal(lastId, Assert.Single(result.Collections["ThroughOutside"]).Id);

                // The select reads the second role of inside alone. The sync of the answer reads it for the answer.
                events = sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray();
                var batches = events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>().Where(v => v.RoleType == m.I12.I12C1Many2Manies).ToArray();
                var batch = Assert.Single(batches, v => v.Associations.Any(holder => holder.ObjectId == insideId));
                Assert.Equal(insideId, Assert.Single(batch.Associations).ObjectId);
                Assert.DoesNotContain(batches, v => v.Associations.Any(holder => holder.ObjectId == outsideId));
                Assert.DoesNotContain(events.OfType<SqlGetCompositesRoleEvent>(), v => v.RoleType == m.I12.I12C1Many2Manies && v.Strategy.ObjectId == outsideId);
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

            HashSet<long> trimToIds;
            using (var transaction = profile.DatabaseConnection.CreateTransaction())
            {
                trimToIds = transaction.Extent<TrimTo>().Select(v => v.Id).ToHashSet();
                Assert.True(trimToIds.Count > 1);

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

            // Workspace Y excludes all three classes. The pull answers no collection and needs no security prefetch.
            sink.TreeByTransaction.Clear();
            var excluded = await profile.CreateExclusiveWorkspace("Y").CreateSession().PullAsync(pulls);
            Assert.Empty(excluded.Collections);
            Assert.DoesNotContain(sink.Trees.SelectMany(v => Events(v.Nodes)), v =>
                v is SqlPrefetchCompositesRoleRelationTableEvent or SqlPrefetchCompositeRoleRelationTableEvent);

            // Both the sort and the mask need the candidates' security before the pull adds the answer. The sync checks the
            // objects in their roles whose class has a mask with security that it reads for all of them at once.
            foreach (var extent in new[]
            {
                new Filter(this.M.TraceX) { Sorting = new[] { new Sort(this.M.TraceX.AllorsString) } },
                new Filter(this.M.TrimFrom),
            })
            {
                sink.TreeByTransaction.Clear();
                var result = await this.Workspace.CreateSession().PullAsync(new Pull { Extent = extent });
                var ids = Assert.Single(result.Collections).Value.Select(v => v.Id).ToHashSet();
                Assert.NotEmpty(ids);
                var all = sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray();
                Assert.DoesNotContain(all.OfType<SqlGetCompositesRoleEvent>(), v => v.RoleType == meta.SecurityTokens || v.RoleType == meta.Revocations);
                var events = all.OfType<SqlPrefetchCompositesRoleRelationTableEvent>().ToArray();
                foreach (var role in new Allors.Database.Meta.IRoleType[] { meta.SecurityTokens, meta.Revocations })
                {
                    var batch = Assert.Single(events, v => v.RoleType == role && v.Associations.Any(holder => ids.Contains(holder.ObjectId)));
                    Assert.True(ids.IsSubsetOf(batch.Associations.Select(v => v.ObjectId)));

                    if (extent.ObjectType == this.M.TrimFrom)
                    {
                        var targetBatch = Assert.Single(events, v => v.RoleType == role && v.Associations.Any(target => trimToIds.Contains(target.ObjectId)));
                        Assert.True(trimToIds.IsSubsetOf(targetBatch.Associations.Select(v => v.ObjectId)));
                    }
                }
            }

            void AssertPrefetchedHolders(IEvent[] events, IEnumerable<TraceX> holders)
            {
                var batch = Assert.Single(events.OfType<SqlPrefetchCompositesRoleRelationTableEvent>(), v => v.RoleType == meta.Many2Manies);
                Assert.Equal(holders.Select(v => v.Id).Order(), batch.Associations.Select(v => v.ObjectId).Order());
                Assert.Null(batch.NestedObjectIds);

                // Roles with the same holders share a prefetch, so one statement reads the unit roles of the class.
                Assert.Single(events.OfType<SqlPrefetchUnitRolesEvent>(), v => v.Class == meta);
            }
        }

        private static IEnumerable<IEvent> Events(IEnumerable<SinkNode> nodes) => nodes.SelectMany(v => Events(v.Nodes).Prepend(v.Event));

        // The Local adapter hands on the exception of the database.
        protected override void AssertRefused<TException>(Exception exception) => Assert.IsType<TException>(exception);
    }
}
