// <copyright file="SaveTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Remote
{
    using System.Threading.Tasks;
    using Xunit;

    public class PushTests : Workspace.PushTests, IClassFixture<Fixture>
    {
        public PushTests(Fixture fixture) : base(fixture) => this.Profile = new Profile();

        public override IProfile Profile { get; }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task EditsDuringPush(bool reset) => this.CheckEditsDuringPush(policy => ((Profile)this.Profile).DatabaseConnection.Policy = policy, reset);
    }
}
