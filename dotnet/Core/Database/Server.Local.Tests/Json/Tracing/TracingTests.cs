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
