// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Threading.Tasks;
    using Xunit;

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
    }
}
