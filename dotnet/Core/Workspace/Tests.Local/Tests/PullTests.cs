// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Database.Services;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;

    public class PullTests : Workspace.PullTests, IClassFixture<Fixture>
    {
        public PullTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task IncludeLeavesOutClassesOutsideTheWorkspace()
        {
            await this.Login("administrator");
            var database = ((Profile)this.Profile).Database;
            var meta = (Allors.Database.Meta.MetaPopulation)database.MetaPopulation;
            database.Services.Get<IMetaCache>().GetWorkspaceClasses("Default").Remove(meta.C2);

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull
            {
                Extent = new Filter(this.M.C1),
                Results = new[]
                {
                    new Result { Include = new[] { new Node(this.M.C1.C1I12One2One), new Node(this.M.C1.C1I12Many2Manies) } }
                }
            });

            var roots = result.GetCollection<C1>();
            var c1b = roots.Single(v => v.Name == "c1B");
            var c1c = roots.Single(v => v.Name == "c1C");
            Assert.Empty(session.Instantiate<C2>());
            Assert.Same(c1b, c1b.C1I12One2One);
            Assert.Null(c1c.C1I12One2One);
            Assert.Same(c1b, Assert.Single(c1b.C1I12Many2Manies));
            Assert.Empty(c1c.C1I12Many2Manies);
        }
    }
}
