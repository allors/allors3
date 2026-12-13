// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System;
    using System.Threading.Tasks;
    using Allors.Database.Domain;
    using Allors.Database.Services;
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
    }
}
