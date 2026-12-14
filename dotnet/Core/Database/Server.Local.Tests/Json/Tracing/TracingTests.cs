// <copyright file="ContentTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the ContentTests type.</summary>

namespace Tests
{
    using System.Collections.Generic;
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
        public void PullExtentExistsWithConditions()
        {
            var m = this.M;
            var database = this.Transaction.Database;
            this.Populate();

            // Every second TraceX object holds the TraceY object with the same index in its many-to-one role. The user may
            // not read that role on x[10], so y[10] counts as held by no object.
            for (var i = 0; i < this.x.Length; i += 2)
            {
                this.x[i].Many2One = this.y[i];
            }

            var permission = new Permissions(this.Transaction).Get(m.TraceX, m.TraceX.Many2One, Allors.Operations.Read);
            this.x[10].AddRevocation(new RevocationBuilder(this.Transaction).WithDeniedPermission(permission).Build());

            // y[12] holds z[0] in its many-to-one role, and y[0] holds z[0] in its one-to-one role.
            this.y[12].Many2One = this.z[0];

            // The mask hides the TrimTo object Trimmed1 and shows Untrimmed1. Recent 1 comes first in the order of the
            // names, but the TrimTo object that it holds is hidden.
            var hidden = new TrimTos(this.Transaction).FindBy(m.TrimTo.Name, "Trimmed1");
            var shown = new TrimTos(this.Transaction).FindBy(m.TrimTo.Name, "Untrimmed1");
            new TrimFromBuilder(this.Transaction).WithName("Recent 1").WithMany2One(hidden).Build();
            var recent2 = new TrimFromBuilder(this.Transaction).WithName("Recent 2").WithMany2One(shown).Build();
            new TrimFromBuilder(this.Transaction).WithName("Recent 3").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            // Each lookup has a condition on the pulled objects beside a predicate along a relation: the TraceY objects that
            // no TraceX object holds, and the first page of the TrimFrom objects that hold a TrimTo object. The last two
            // lookups have no candidates.
            var unheld = new Allors.Database.Data.Not(new Allors.Database.Data.Exists(m.TraceX.Many2One.AssociationType));
            Allors.Database.Data.Pull OfTraceY(Allors.Database.Data.IPredicate condition, Allors.Database.Data.IPredicate relation) => new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(m.TraceY) { Predicate = new Allors.Database.Data.And(condition, relation) },
            };

            // A nested extent has candidates of its own: here, the TraceZ objects that a TraceY object holds in its
            // one-to-one role.
            var heldOrUnheld = new Allors.Database.Data.Or(
                new Allors.Database.Data.ContainedIn(m.TraceY.Many2One)
                {
                    Extent = new Allors.Database.Data.Extent(m.TraceZ) { Predicate = new Allors.Database.Data.Exists(m.TraceY.One2One.AssociationType) },
                },
                unheld);

            Allors.Database.Data.Pull FirstTrimFrom(string name, Allors.Database.Data.IPredicate relation) => new Allors.Database.Data.Pull
            {
                Extent = new Allors.Database.Data.Extent(m.TrimFrom)
                {
                    Predicate = new Allors.Database.Data.And(new Allors.Database.Data.Like(m.TrimFrom.Name) { Value = name }, relation),
                    Sorting = new[] { new Allors.Database.Data.Sort(m.TrimFrom.Name) { SortDirection = Allors.SortDirection.Ascending } },
                },
                Results = new[] { new Allors.Database.Data.Result { Take = 1 } },
            };

            Allors.Database.Data.Like StartsWith(string prefix) => new Allors.Database.Data.Like(m.TraceY.AllorsString) { Value = $"{prefix}%" };

            // Of the TraceY objects whose string starts with Y1 or Y2, those with an odd index and y[10] count as held by no
            // object.
            long[] TraceYs(params int[] indices) => indices.Select(v => this.y[v].Id).Order().ToArray();
            var unheldY1 = new[] { 1, 10, 11, 13, 15, 17, 19 };
            var unheldY2 = new[] { 21, 23, 25, 27, 29 };
            var exists = new Allors.Database.Data.Exists(m.TrimFrom.Many2One);
            var instanceOf = new Allors.Database.Data.Instanceof(m.TrimFrom.Many2One) { ObjectType = m.TrimTo };

            var lookups = new (string Name, Allors.Database.Data.Pull Pull, string Argument, long[] Expected)[]
            {
                ("Not Exists along an association", OfTraceY(StartsWith("Y1"), unheld), null, TraceYs(unheldY1)),
                ("Not Exists along an association, beside a group of conditions", OfTraceY(new Allors.Database.Data.Or(StartsWith("Y1"), StartsWith("Y2")), unheld), null, TraceYs(unheldY1.Concat(unheldY2).ToArray())),
                ("Not Exists along an association, beside a condition with an argument", OfTraceY(new Allors.Database.Data.Like(m.TraceY.AllorsString) { Parameter = "text" }, unheld), "Y1%", TraceYs(unheldY1)),
                ("Not Exists along an association, after a nested extent", OfTraceY(StartsWith("Y1"), heldOrUnheld), null, TraceYs(unheldY1.Append(12).ToArray())),
                ("Exists along a role with a mask, first page", FirstTrimFrom("Recent%", exists), null, new[] { recent2.Id }),
                ("Instanceof along a role with a mask, first page", FirstTrimFrom("Recent%", instanceOf), null, new[] { recent2.Id }),
                ("Not Exists along an association, no candidates", OfTraceY(StartsWith("None"), unheld), null, System.Array.Empty<long>()),
                ("Exists along a role with a mask, no candidates", FirstTrimFrom("None%", exists), null, System.Array.Empty<long>()),
            };

            // The SQL adapters record the objects whose security a lookup loads, for its access checks and for its answer.
            // The other adapters only answer.
            var loaded = new HashSet<long>();
            if (database is Database sql)
            {
                sql.Sink = new Sink
                {
                    PostOnAfter = v =>
                    {
                        if (v is SqlPrefetchCompositesRoleRelationTableEvent prefetch && prefetch.RoleType == m.Object.SecurityTokens)
                        {
                            loaded.UnionWith(prefetch.Associations.Select(w => w.ObjectId));
                        }
                    },
                };
            }

            (long[] Ids, long[] Loaded) Lookup(Allors.Database.Data.Pull pull, string argument)
            {
                this.Transaction = database.CreateTransaction();
                this.SetUser("jane@example.com");
                var api = new Api(this.Transaction, "Default", CancellationToken.None);

                var json = pull.ToJson(this.UnitConvert);
                if (argument != null)
                {
                    json.a = new Dictionary<string, object> { ["text"] = argument };
                }

                loaded.Clear();
                var response = api.Pull(new PullRequest { l = new[] { json } });
                var ids = response.c.TryGetValue(pull.Extent.ObjectType.PluralName, out var collection) ? collection : System.Array.Empty<long>();
                var answer = (ids.Order().ToArray(), loaded.Order().ToArray());

                // On PostgreSQL an open transaction keeps its locks, and the next test truncates the tables.
                this.Transaction.Rollback();
                return answer;
            }

            var before = lookups.Select(v => Lookup(v.Pull, v.Argument)).ToArray();

            // Records that no candidate relates to: TraceY objects outside the conditions, each held by a new TraceX object,
            // and TrimFrom objects outside the conditions, each holding a new TrimTo object.
            this.Transaction = database.CreateTransaction();
            for (var i = 0; i < 10; i++)
            {
                new TraceXBuilder(this.Transaction).WithMany2One(new TraceYBuilder(this.Transaction).WithAllorsString($"U{i}").Build()).Build();
                new TrimFromBuilder(this.Transaction).WithName($"Other {i}").WithMany2One(new TrimToBuilder(this.Transaction).WithName($"Other {i}").Build()).Build();
            }

            this.Transaction.Derive();
            this.Transaction.Commit();

            var after = lookups.Select(v => Lookup(v.Pull, v.Argument)).ToArray();

            Assert.All(lookups.Select((v, i) => (v.Name, v.Expected, Before: before[i], After: after[i])), v =>
            {
                Assert.Equal(v.Expected, v.Before.Ids);
                Assert.Equal(v.Before.Ids, v.After.Ids);
                Assert.Equal(v.Before.Loaded, v.After.Loaded);
            });

            // Without candidates, a lookup loads the security of no object.
            Assert.Empty(before[^2].Loaded);
            Assert.Empty(before[^1].Loaded);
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
