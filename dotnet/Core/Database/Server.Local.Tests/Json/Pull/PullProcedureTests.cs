// <copyright file="PullProcedureTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Allors.Database.Domain;
    using Allors.Database.Protocol.Json;
    using Allors.Protocol.Json.Api.Pull;
    using Allors.Protocol.Json.Data;
    using Xunit;

    public class PullProcedureTests : ApiTest, IClassFixture<Fixture>
    {
        public PullProcedureTests(Fixture fixture) : base(fixture)
        {
        }

        [Theory]
        [InlineData("create")]
        [InlineData("change")]
        [InlineData("delete")]
        [InlineData("commit")]
        public void ProcedureOnlyReads(string write)
        {
            this.SetUser("jane@example.com");

            var pullRequest = new PullRequest
            {
                p = new Procedure { n = "TestWrite", v = new Dictionary<string, string> { { "write", write } } },
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var exception = Assert.Throws<InvalidOperationException>(() => api.Pull(pullRequest));

            Assert.Contains("The procedure TestWrite only reads", exception.Message);

            // The procedure wrote nothing, and its transaction can write again.
            Assert.False(this.Transaction.IsReadOnly);

            var organisations = new Organisations(this.Transaction);
            Assert.NotNull(organisations.FindBy(this.M.Organisation.Name, "Acme"));
            Assert.Null(organisations.FindBy(this.M.Organisation.Name, "Changed"));
            Assert.Null(organisations.FindBy(this.M.Organisation.Name, "Created"));

            new OrganisationBuilder(this.Transaction).WithName("Written").Build();
            this.Transaction.Commit();
        }
    }
}
