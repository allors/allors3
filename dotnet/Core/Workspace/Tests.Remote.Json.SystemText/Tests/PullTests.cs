// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Remote
{
    using System;
    using System.Net;
    using System.Net.Http;
    using Xunit;

    public class PullTests : Workspace.PullTests, IClassFixture<Fixture>
    {
        public PullTests(Fixture fixture) : base(fixture) => this.Profile = new Profile();

        public override IProfile Profile { get; }

        // The JSON API answers HTTP 500, and the Remote adapter throws for that status.
        protected override void AssertRefused<TException>(Exception exception) =>
            Assert.Equal(HttpStatusCode.InternalServerError, Assert.IsType<HttpRequestException>(exception).StatusCode);
    }
}
