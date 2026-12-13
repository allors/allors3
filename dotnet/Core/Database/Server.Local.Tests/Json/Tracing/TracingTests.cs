// <copyright file="ContentTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the ContentTests type.</summary>

namespace Tests
{
    using System.Linq;
    using System.Threading;
    using Allors.Database.Adapters.Sql;
    using Allors.Database.Adapters.Sql.Tracing;
    using Allors.Database.Domain;
    using Allors.Database.Protocol.Json;
    using Allors.Protocol.Json;
    using Allors.Protocol.Json.Api.Pull;
    using Allors.Protocol.Json.Api.Sync;
    using Allors.Protocol.Json.SystemTextJson;
    using Xunit;

    public class TracingTests : ApiTest, IClassFixture<Fixture>
    {
        private TraceX[] x;
        private TraceY[] y;
        private TraceZ[] z;

        public TracingTests(Fixture fixture) : base(fixture) => this.UnitConvert = new UnitConvert();

        public IUnitConvert UnitConvert { get; }

        [Fact]
        public void PullManyObjects()
        {
            // The events under test are those of the SQL adapters.
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();

            var sink = new Sink();
            database.Sink = sink;

            this.Transaction = database.CreateTransaction();
            this.SetUser("jane@example.com");

            var tree = sink.TreeByTransaction[this.Transaction];

            //sink.Breaker = v =>
            //{
            //    return v.Kind == EventKind.CommandsInstantiateObject;
            //};

            var pullRequest = new PullRequest
            {
                l = Enumerable.Range(0, 100).Select(v => new Allors.Protocol.Json.Data.Pull
                {
                    o = this.x[v].Id
                }).ToArray()
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);

            tree.Clear();
            var pullResponse = api.Pull(pullRequest);

            var nodes = tree.Nodes[0].Nodes;

            Assert.Single(nodes.Where(v => v.Event is SqlInstantiateObjectEvent));
            Assert.Equal(3, nodes.Count(v => v.Event is SqlInstantiateReferencesEvent));
            Assert.All(nodes, v => Assert.Empty(v.Nodes));

            this.Transaction.Rollback();

            tree.Clear();

            pullResponse = api.Pull(pullRequest);

            nodes = tree.Nodes[0].Nodes;

            Assert.Single(nodes.Where(v => v.Event is SqlGetVersionsEvent));
            Assert.Empty(nodes.Where(v => v.Event is SqlInstantiateObjectEvent));
            Assert.Empty(nodes.Where(v => v.Event is SqlInstantiateReferencesEvent));
            Assert.All(nodes, v => Assert.Empty(v.Nodes));
        }

        [Fact]
        public void PullInclude()
        {
            // The events under test are those of the SQL adapters.
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();

            var sink = new Sink();
            database.Sink = sink;

            this.Transaction = database.CreateTransaction();
            this.SetUser("jane@example.com");

            var tree = sink.TreeByTransaction[this.Transaction];

            tree.Clear();

            var pullRequest = new PullRequest
            {
                d = new[]
                {
                    new PullDependency
                    {
                        o = this.M.TraceX.Tag,
                        r = this.M.TraceX.One2One.RelationType.Tag,
                    },
                    new PullDependency
                    {
                        o = this.M.TraceY.Tag,
                        r = this.M.TraceY.One2One.RelationType.Tag,
                    },
                },
                l = Enumerable.Range(0, 100).Select(v => new Allors.Protocol.Json.Data.Pull
                {
                    o = this.x[v].Id
                }).ToArray()
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var pullResponse = api.Pull(pullRequest);

            tree.Clear();
            pullResponse = api.Pull(pullRequest);

            Assert.Single(tree.Nodes);

            var pullEventNode = tree.Nodes[0];

            Assert.True(pullEventNode.Event is PullEvent);

            var nodes = pullEventNode.Nodes;

            Assert.All(nodes, v => Assert.StartsWith("SqlPrefetch", v.Event.GetType().Name));
            Assert.All(nodes, v => Assert.Empty(v.Nodes));

            this.Transaction.Rollback();
            tree.Clear();

            //sink.Breaker = v =>
            //{
            //    return v.Kind == EventKind.PrefetcherPrefetchCompositesRoleRelationTable;
            //};

            pullResponse = api.Pull(pullRequest);
        }

        [Fact]
        public void PullSelectAssociation()
        {
            // The events under test are those of the SQL adapters.
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();

            foreach (var traceY in this.y)
            {
                traceY.Many2One = this.z[0];
            }

            for (var i = 0; i < this.x.Length; i++)
            {
                this.x[i].Many2One = this.y[i];
            }

            // These objects are reached only by the nested select, so their security roles are still cold.
            var nestedTargets = Enumerable.Range(0, 10)
                .Select(_ => new TraceXBuilder(this.Transaction).WithMany2Many(this.y[0]).Build())
                .ToArray();
            this.x[1].AddMany2Many(this.y[1]);

            // The hub reaches these objects through a to-many role. Each is in the One2Manies of one cold object and in the
            // Many2Manies of another, so a later association of the select leads to cold objects.
            var spread = Enumerable.Range(0, 10)
                .Select(_ => new TraceYBuilder(this.Transaction).Build())
                .ToArray();
            var hub = new TraceXBuilder(this.Transaction).Build();
            foreach (var traceY in spread)
            {
                hub.AddMany2Many(traceY);
            }

            var toOneTargets = spread.Select(v => new TraceXBuilder(this.Transaction).WithOne2Many(v).Build()).ToArray();
            var toManyTargets = spread.Select(v => new TraceXBuilder(this.Transaction).WithMany2Many(v).Build()).ToArray();

            this.Transaction.Commit();

            var sink = new Sink();
            database.Sink = sink;

            this.Transaction = database.CreateTransaction();
            this.SetUser("jane@example.com");

            var tree = sink.TreeByTransaction[this.Transaction];

            var pull = new Allors.Database.Data.Pull
            {
                Object = this.z[0],
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = "Associated", Select = new Allors.Database.Data.Select(this.M.TraceZ.TraceYsWhereMany2One) },
                },
            };

            var pullRequest = new PullRequest { l = new[] { pull.ToJson(this.UnitConvert) } };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);

            tree.Clear();
            var pullResponse = api.Pull(pullRequest);

            Assert.Equal(this.y.Length, pullResponse.c["Associated"].Length);

            var nodes = tree.Nodes[0].Nodes;

            // The access control lists of the associated objects are built from prefetched roles, not from a read for each object.
            Assert.InRange(nodes.Count(v => v.Event is SqlGetCompositesRoleEvent), 0, this.y.Length - 1);
            Assert.All(nodes, v => Assert.Empty(v.Nodes));

            var extentPull = new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(this.M.TraceY),
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = "Associated", Select = new Allors.Database.Data.Select(this.M.TraceX.One2One.AssociationType) },
                },
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { extentPull.ToJson(this.UnitConvert) } });

            Assert.Equal(this.x.Select(v => v.Id).OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations)
                && read.Strategy.Class == this.M.TraceX);

            var toManyExtentPull = new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(this.M.TraceY),
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = "Associated", Select = new Allors.Database.Data.Select(this.M.TraceX.Many2One.AssociationType) },
                },
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { toManyExtentPull.ToJson(this.UnitConvert) } });

            Assert.Equal(this.x.Select(v => v.Id).OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));

            // A to-many association is prefetched once for the objects of the extent: nothing runs for each object on its own.
            Assert.InRange(tree.Nodes[0].Nodes.Count, 0, this.y.Length - 1);

            var nestedPull = new Allors.Database.Data.Pull
            {
                Object = this.x[0],
                Results = new[]
                {
                    new Allors.Database.Data.Result
                    {
                        Name = "Associated",
                        Select = new Allors.Database.Data.Select(this.M.TraceX.One2One, this.M.TraceX.Many2Manies.AssociationType),
                    },
                },
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { nestedPull.ToJson(this.UnitConvert) } });

            var nestedIds = nestedTargets.Select(v => v.Id).ToHashSet();
            Assert.Equal(nestedIds.OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations)
                && nestedIds.Contains(read.Strategy.ObjectId));

            // After a to-many role, a later association is prefetched once for all the objects that the role reaches.
            var toManyPull = new Allors.Database.Data.Pull
            {
                Object = hub,
                Results = new[]
                {
                    new Allors.Database.Data.Result
                    {
                        Name = "Associated",
                        Select = new Allors.Database.Data.Select(this.M.TraceX.Many2Manies, this.M.TraceX.Many2Manies.AssociationType),
                    },
                },
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { toManyPull.ToJson(this.UnitConvert) } });

            var toManyIds = toManyTargets.Select(v => v.Id).ToHashSet();
            Assert.Equal(toManyIds.Append(hub.Id).OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations)
                && toManyIds.Contains(read.Strategy.ObjectId));

            var toOnePull = new Allors.Database.Data.Pull
            {
                Object = hub,
                Results = new[]
                {
                    new Allors.Database.Data.Result
                    {
                        Name = "Associated",
                        Select = new Allors.Database.Data.Select(this.M.TraceX.Many2Manies, this.M.TraceX.One2Manies.AssociationType),
                    },
                },
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { toOnePull.ToJson(this.UnitConvert) } });

            var toOneIds = toOneTargets.Select(v => v.Id).ToHashSet();
            Assert.Equal(toOneIds.OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations)
                && toOneIds.Contains(read.Strategy.ObjectId));

            var nestedExtentPull = new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(this.M.TraceX),
                Results = nestedPull.Results,
            };

            tree.Clear();
            pullResponse = api.Pull(new PullRequest { l = new[] { nestedExtentPull.ToJson(this.UnitConvert) } });

            Assert.Equal(nestedIds.Append(this.x[1].Id).OrderBy(v => v), pullResponse.c["Associated"].OrderBy(v => v));
            Assert.Single(tree.Nodes[0].Nodes, v => v.Event is SqlPrefetchCompositesAssociationRelationTableEvent prefetch
                && prefetch.AssociationType == this.M.TraceX.Many2Manies.AssociationType);

            // The role of the first step is prefetched once for the objects of the extent, not read for each of them.
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositeRoleEvent read && read.RoleType == this.M.TraceX.One2One);
        }

        [Fact]
        public void PullSelectRole()
        {
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();
            var shownId = new TrimTos(this.Transaction).FindBy(this.M.TrimTo.Name, "Untrimmed1").Id;
            // The one-step and two-step selects need distinct targets so that both start with cold security.
            for (var i = 0; i < this.x.Length; i++)
            {
                this.x[i].Many2One = new TraceYBuilder(this.Transaction).WithMany2One(this.z[i]).Build();
            }

            var end = new C1Builder(this.Transaction).Build();
            var next = new C1Builder(this.Transaction).WithC1C1Many2One(end).Build();
            var visible = new C2Builder(this.Transaction).WithC2C1Many2Many(next).Build();
            var hidden = new C2Builder(this.Transaction).WithC2C1Many2Many(next).Build();
            var source = new C1Builder(this.Transaction).WithC1C2Many2Many(visible).WithC1C2Many2Many(hidden).Build();
            database.Services.Get<IWorkspaceMask>().GetMasks("Default").Add(this.M.C2, this.M.C2.C2AllorsString);
            var maskPermission = new Permissions(this.Transaction).Get(this.M.C2, this.M.C2.C2AllorsString, Allors.Operations.Read);
            hidden.AddRevocation(new RevocationBuilder(this.Transaction).WithDeniedPermission(maskPermission).Build());
            this.Transaction.Derive();
            this.Transaction.Commit();

            Allors.Database.Data.Pull SelectRole(Allors.Database.Meta.IRoleType roleType, string name) => new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(roleType.AssociationType.ObjectType),
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = name, Select = new Allors.Database.Data.Select(roleType) },
                },
            };

            var nested = new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(this.M.TraceX),
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = "Nested", Select = new Allors.Database.Data.Select(this.M.TraceX.Many2One, this.M.TraceY.Many2One) },
                },
            };

            var throughMask = new Allors.Database.Data.Pull
            {
                Object = source,
                Results = new[]
                {
                    new Allors.Database.Data.Result { Name = "ThroughMask", Select = new Allors.Database.Data.Select(this.M.C1.C1C2Many2Manies, this.M.C2.C2C1Many2Manies, this.M.C1.C1C1Many2One) },
                },
            };
            var pulls = new[] { nested, SelectRole(this.M.TrimFrom.Many2One, "Trimmed"), SelectRole(this.M.TraceX.One2One, "Untrimmed"), throughMask };
            var sink = new Sink();
            database.Sink = sink;
            this.Transaction = database.CreateTransaction();
            this.SetUser("jane@example.com");
            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var tree = sink.TreeByTransaction[this.Transaction];

            tree.Clear();
            var response = api.Pull(new PullRequest { l = pulls.Select(v => v.ToJson(this.UnitConvert)).ToArray() });

            Assert.Equal(this.z.Select(v => v.Id).OrderBy(v => v), response.c["Nested"].OrderBy(v => v));
            Assert.Equal(shownId, Assert.Single(response.c["Trimmed"]));
            Assert.Equal(this.y.Select(v => v.Id).OrderBy(v => v), response.c["Untrimmed"].OrderBy(v => v));
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations)
                && (read.Strategy.Class == this.M.TrimTo || read.Strategy.Class == this.M.TraceY));

            // Both C2 objects allow the second role. Only the visible one can supply that step of the select.
            Assert.Equal(end.Id, Assert.Single(response.c["ThroughMask"]));
            var batch = Assert.Single(tree.Nodes[0].Nodes.Select(v => v.Event).OfType<SqlPrefetchCompositesRoleRelationTableEvent>(),
                v => v.RoleType == this.M.C2.C2C1Many2Manies);
            Assert.Equal(visible.Id, Assert.Single(batch.Associations).ObjectId);
            Assert.DoesNotContain(tree.Nodes[0].Nodes, v => v.Event is SqlGetCompositesRoleEvent read
                && read.RoleType == this.M.C2.C2C1Many2Manies && read.Strategy.ObjectId == hidden.Id);
        }

        [Fact]
        public void PullExtentPredicate()
        {
            // The events under test are those of the SQL adapters.
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();

            for (var i = 0; i < this.x.Length; i++)
            {
                this.x[i].Many2One = this.y[i];
                this.y[i].Many2One = this.z[i];
            }

            this.Transaction.Commit();

            var sink = new Sink();
            database.Sink = sink;

            SinkNode[] Pull(Allors.Database.Data.IExtent extent)
            {
                this.Transaction = database.CreateTransaction();
                this.SetUser("jane@example.com");

                var tree = sink.TreeByTransaction[this.Transaction];
                var api = new Api(this.Transaction, "Default", CancellationToken.None);

                tree.Clear();
                var pullResponse = api.Pull(new PullRequest { l = new[] { new Allors.Database.Data.Pull { Extent = extent }.ToJson(this.UnitConvert) } });

                Assert.Equal(100, pullResponse.c[extent.ObjectType.PluralName].Length);
                var events = tree.Nodes[0].Nodes.ToArray();

                // On PostgreSQL an open transaction keeps its locks, and the next test truncates the tables.
                this.Transaction.Rollback();
                return events;
            }

            string[] Kinds(SinkNode[] nodes) => nodes.Select(v => v.Event.GetType().Name).OrderBy(v => v).ToArray();

            bool ReadsSecurity(SinkNode node) => node.Event is SqlGetCompositesRoleEvent read
                && (read.RoleType == this.M.Object.SecurityTokens || read.RoleType == this.M.Object.Revocations);

            // The objects on the other side of an association, and the objects of a nested extent, have their security
            // loaded once, not for each object. These pulls come first: the database caches the roles that a pull reads,
            // and the security of the objects that they check must still be cold.
            var alongAssociation = new Allors.Database.Data.Extent(this.M.TraceY) { Predicate = new Allors.Database.Data.Exists(this.M.TraceX.Many2One.AssociationType) };
            var nodes = Pull(alongAssociation);
            Assert.DoesNotContain(nodes, ReadsSecurity);
            Assert.All(nodes, v => Assert.Empty(v.Nodes));

            var nested = new Allors.Database.Data.Extent(this.M.TraceY)
            {
                Predicate = new Allors.Database.Data.ContainedIn(this.M.TraceY.Many2One)
                {
                    Extent = new Allors.Database.Data.Extent(this.M.TraceZ) { Predicate = new Allors.Database.Data.Like(this.M.TraceZ.AllorsString) { Value = "Z%" } },
                },
            };

            nodes = Pull(nested);
            Assert.DoesNotContain(nodes, ReadsSecurity);
            Assert.All(nodes, v => Assert.Empty(v.Nodes));

            var plain = new Allors.Database.Data.Extent(this.M.TraceX);
            Pull(plain);

            // The roles of a condition and a sort are checked with the security that the pull loads anyway.
            var conditioned = new Allors.Database.Data.Extent(this.M.TraceX)
            {
                Predicate = new Allors.Database.Data.Like(this.M.TraceX.AllorsString) { Value = "X%" },
                Sorting = new[] { new Allors.Database.Data.Sort(this.M.TraceX.AllorsString) { SortDirection = Allors.SortDirection.Ascending } },
            };

            Assert.Equal(Kinds(Pull(plain)), Kinds(Pull(conditioned)));
        }

        [Fact]
        public void Sync()
        {
            // The events under test are those of the SQL adapters.
            if (this.Transaction.Database is not Database database)
            {
                return;
            }

            this.Populate();

            // The adapters keep One2Manies in the table of TraceY: x[1] holds y[1] in it, x[0] holds nothing.
            this.x[1].AddOne2Many(this.y[1]);
            this.Transaction.Commit();

            var sink = new Sink();
            database.Sink = sink;

            this.Transaction = database.CreateTransaction();
            this.SetUser("jane@example.com");

            var tree = sink.TreeByTransaction[this.Transaction];

            tree.Clear();

            var syncRequest = new SyncRequest
            {
                o = new[] { this.x[0].Id, this.x[1].Id },
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var syncResponse = api.Sync(syncRequest);

            // The first sync takes the to-many roles of both objects from its prefetch, the empty One2Manies of x[0] as well:
            // no statement reads one of them for an object alone.
            Assert.Empty(tree.Nodes[0].Nodes.Where(v => v.Event is SqlGetCompositesRoleEvent));
            Assert.Null(syncResponse.o.Single(v => v.i == this.x[0].Id).GetRole(this.M.TraceX.One2Manies));
            Assert.Equal(new[] { this.y[1].Id }, syncResponse.o.Single(v => v.i == this.x[1].Id).GetRole(this.M.TraceX.One2Manies)?.c);

            tree.Clear();
            syncResponse = api.Sync(syncRequest);

            var syncEventNode = tree.Nodes[0];

            Assert.True(syncEventNode.Event is SyncEvent);

            var nodes = syncEventNode.Nodes;

            Assert.All(nodes, v => Assert.StartsWith("SqlPrefetch", v.Event.GetType().Name));
            Assert.All(nodes, v => Assert.Empty(v.Nodes));
        }

        private void Populate()
        {
            this.x = new TraceX[100];
            this.y = new TraceY[100];
            this.z = new TraceZ[100];

            for (var i = 0; i < 100; i++)
            {
                this.x[i] = new TraceXBuilder(this.Transaction)
                    .WithAllorsString($"X{i}")
                    .Build();

                this.y[i] = new TraceYBuilder(this.Transaction)
                    .WithAllorsString($"Y{i}")
                    .Build();

                this.z[i] = new TraceZBuilder(this.Transaction)
                    .WithAllorsString($"Z{i}")
                    .Build();
            }

            for (var i = 0; i < 100; i++)
            {
                this.x[i].One2One = this.y[i];
                this.y[i].One2One = this.z[i];
            }

            this.Transaction.Commit();
        }
    }
}
