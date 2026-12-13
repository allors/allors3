// <copyright file="PreparedExtentTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain.Tests
{
    using System;
    using System.Collections.Generic;
    using Allors.Database.Data;
    using Allors.Protocol.Json.SystemTextJson;
    using Database;
    using Domain;
    using Protocol.Json;
    using Services;
    using Xunit;

    public class PersistentPreparedExtentTests : DomainTest, IClassFixture<Fixture>
    {
        public PersistentPreparedExtentTests(Fixture fixture) : base(fixture) { }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void WithDeletedObject(bool contains, bool withParameter)
        {
            var person = new People(this.Transaction).FindBy(this.M.Person.UserName, "jenny@example.com");
            var parameter = withParameter ? "person" : null;
            IPredicate predicate = contains
                ? new Contains(this.M.Organisation.Employees) { Object = person, Parameter = parameter }
                : new Equals(this.M.Organisation.Owner) { Object = person, Parameter = parameter };
            var id = Guid.NewGuid();
            var saved = new PersistentPreparedExtentBuilder(this.Transaction).WithUniqueId(id).Build();
            saved.Extent = new Allors.Database.Data.Extent(this.M.Organisation) { Predicate = predicate };
            var other = new PersonBuilder(this.Transaction).WithFirstName("Other").WithLastName("Doe").Build();
            var organisation = new OrganisationBuilder(this.Transaction).WithName("Other").WithIncorporationDate(this.Transaction.Now()).WithOwner(other).WithEmployee(other).Build();
            this.Transaction.Commit();

            person.Strategy.Delete();
            this.Transaction.Commit();

            var extentService = this.Transaction.Database.Services.Get<IPreparedExtents>();
            if (withParameter)
            {
                // The argument still names the object after the saved one has gone.
                var arguments = new Arguments(new Dictionary<string, object> { { "person", other.Id } }, new UnitConvert());
                Assert.Equal(new[] { organisation }, extentService.Get(id).Build(this.Transaction, arguments));
            }
            else
            {
                Assert.Empty(extentService.Get(id).Build(this.Transaction));
            }
        }

        [Fact]
        public async void WithParameter()
        {
            var organisations = new Organisations(this.Transaction).Extent().ToArray();

            var extentService = this.Transaction.Database.Services.Get<IPreparedExtents>();
            var organizationByName = extentService.Get(PersistentPreparedExtents.ByName);

            var arguments = new Arguments(new Dictionary<string, object>
            {
                { "name", "Acme" },
            }, new UnitConvert());

            Extent<Organisation> organizations = organizationByName.Build(this.Transaction, arguments).ToArray();

            Assert.Single(organizations);

            var organization = organizations[0];

            Assert.Equal("Acme", organization.Name);
        }
    }
}
