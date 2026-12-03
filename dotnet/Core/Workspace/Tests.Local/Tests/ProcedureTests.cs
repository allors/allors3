// <copyright file="ObjectTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System;
    using System.Collections.Generic;
    using Allors.Workspace.Data;
    using Xunit;

    public class ProcedureTests : Workspace.ProcedureTests, IClassFixture<Fixture>
    {
        public ProcedureTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Theory]
        [InlineData("create")]
        [InlineData("change")]
        [InlineData("delete")]
        [InlineData("commit")]
        public async void ProcedureOnlyReads(string write)
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();

            var procedure = new Procedure("TestWrite")
            {
                Values = new Dictionary<string, string> { { "write", write } }
            };

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => session.CallAsync(procedure));

            Assert.Contains("The procedure TestWrite only reads", exception.Message);
        }
    }
}
