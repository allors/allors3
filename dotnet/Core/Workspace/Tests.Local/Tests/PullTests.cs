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
    using Allors.Database.Adapters.Sql.Tracing;
    using Allors.Database.Domain;
    using Allors.Database.Tracing;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Xunit;

    public class PullTests : Workspace.PullTests, IClassFixture<Fixture>
    {
        public PullTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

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

                transaction.Derive();
                transaction.Commit();
            }

            var sink = new Sink();
            database.Sink = sink;

            var pulls = new[] { new Pull { Extent = new Filter(this.M.TraceX) }, new Pull { Extent = new Filter(this.M.TraceZ) } };

            async Task<IEvent[]> Pulled(IWorkspace workspace)
            {
                sink.TreeByTransaction.Clear();
                var result = await workspace.CreateSession().PullAsync(pulls);
                Assert.Equal(100, result.GetCollection<Allors.Workspace.Domain.TraceX>().Length);
                Assert.Equal(100, result.GetCollection<Allors.Workspace.Domain.TraceZ>().Length);
                return sink.Trees.SelectMany(v => Events(v.Nodes)).ToArray();
            }

            // A workspace without records of the objects reads their workspace roles per class, before and after the
            // database has cached them, and learns the objects in those roles without reading their versions one holder
            // at a time.
            foreach (var workspace in new[] { this.Workspace, profile.CreateExclusiveWorkspace() })
            {
                var events = await Pulled(workspace);
                Assert.DoesNotContain(events, v => v is SqlGetVersionsEvent or SqlGetUnitRolesEvent or SqlGetCompositeRoleEvent);
                Assert.DoesNotContain(events, v => v is SqlGetCompositesRoleEvent read && read.RoleType.RelationType.WorkspaceNames.Length > 0);
            }

            // A workspace whose records are current reads no roles.
            Assert.DoesNotContain(await Pulled(this.Workspace), v => v is SqlGetVersionsEvent or SqlGetUnitRolesEvent or SqlGetCompositeRoleEvent or SqlGetCompositesRoleEvent || v.GetType().Name.StartsWith("SqlPrefetch", StringComparison.Ordinal));

            static IEnumerable<IEvent> Events(IEnumerable<SinkNode> nodes) => nodes.SelectMany(v => Events(v.Nodes).Prepend(v.Event));
        }
    }
}
