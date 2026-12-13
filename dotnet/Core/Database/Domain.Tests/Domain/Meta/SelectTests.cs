// <copyright file="PathTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain.Tests
{
    using System.Collections.Generic;
    using Database.Data;
    using Moq;
    using Xunit;

    public class SelectTests : DomainTest, IClassFixture<Fixture>
    {
        public SelectTests(Fixture fixture) : base(fixture) { }

        [Fact]
        public void SingleSourceToOneSelectChecksEachStepOnce()
        {
            var end = new C1Builder(this.Transaction).Build();
            var second = new C1Builder(this.Transaction).WithC1C1Many2One(end).Build();
            var first = new C1Builder(this.Transaction).WithC1C1Many2One(second).Build();
            var source = new C1Builder(this.Transaction).WithC1C1Many2One(first).Build();
            var role = this.M.C1.C1C1Many2One;
            var select = new Select(role, role, role);
            var acls = this.AclsMock.Object;
            var policyCache = this.Transaction.Database.Services.Get<IPrefetchPolicyCache>();

            select.PrefetchAssociations(new[] { source }, acls, v => true, policyCache, this.Transaction);

            Assert.Same(end, select.Get(source, acls, v => true));
            Mock.Get(acls[source]).Verify(acl => acl.CanRead(role), Times.Exactly(3));
        }

        [Fact]
        public void ToManyStepReachingOneObjectChecksEachLaterStepOnce()
        {
            var end = new C1Builder(this.Transaction).Build();
            var second = new C1Builder(this.Transaction).WithC1C1Many2One(end).Build();
            var first = new C1Builder(this.Transaction).WithC1C1Many2One(second).Build();
            var source = new C1Builder(this.Transaction).WithC1C1One2Many(first).Build();
            var role = this.M.C1.C1C1Many2One;
            var select = new Select(this.M.C1.C1C1One2Manies, role, role);
            var acls = this.AclsMock.Object;
            var policyCache = this.Transaction.Database.Services.Get<IPrefetchPolicyCache>();

            select.PrefetchAssociations(new[] { source }, acls, v => true, policyCache, this.Transaction);

            Assert.Same(end, Assert.Single((ISet<object>)select.Get(source, acls, v => true)));
            Mock.Get(acls[source]).Verify(acl => acl.CanRead(role), Times.Exactly(2));
        }

        [Fact]
        public void One2ManyWithPropertyTypes()
        {
            var c2A = new C2Builder(this.Transaction).WithC2AllorsString("c2A").Build();
            var c2B = new C2Builder(this.Transaction).WithC2AllorsString("c2B").Build();
            var c2C = new C2Builder(this.Transaction).WithC2AllorsString("c2C").Build();

            var c1a = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1A")
                .WithC1C2One2Many(c2A)
                .Build();

            var c1b = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1B")
                .WithC1C2One2Many(c2B)
                .WithC1C2One2Many(c2C)
                .Build();

            this.Transaction.Derive();

            var path = new Select(this.M.C1.C1C2One2Manies, this.M.C2.C2AllorsString);

            var result = (ISet<object>)path.Get(c1a, this.AclsMock.Object, v => true);
            Assert.Equal(1, result.Count);
            Assert.True(result.Contains("c2A"));

            result = (ISet<object>)path.Get(c1b, this.AclsMock.Object, v => true);
            Assert.Equal(2, result.Count);
            Assert.True(result.Contains("c2B"));
            Assert.True(result.Contains("c2C"));
        }

        [Fact]
        public void One2ManyWithPropertyTypeIds()
        {
            var c2A = new C2Builder(this.Transaction).WithC2AllorsString("c2A").Build();
            var c2B = new C2Builder(this.Transaction).WithC2AllorsString("c2B").Build();
            var c2C = new C2Builder(this.Transaction).WithC2AllorsString("c2C").Build();

            var c1a = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1A")
                .WithC1C2One2Many(c2A)
                .Build();

            var c1b = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1B")
                .WithC1C2One2Many(c2B)
                .WithC1C2One2Many(c2C)
                .Build();

            this.Transaction.Derive();

            var path = new Select(this.M.C1.C1C2One2Manies, this.M.C2.C2AllorsString);

            var result = (ISet<object>)path.Get(c1a, this.AclsMock.Object, v => true);
            Assert.Equal(1, result.Count);
            Assert.True(result.Contains("c2A"));

            result = (ISet<object>)path.Get(c1b, this.AclsMock.Object, v => true);
            Assert.Equal(2, result.Count);
            Assert.True(result.Contains("c2B"));
            Assert.True(result.Contains("c2C"));
        }

        [Fact]
        public void One2ManyWithPropertyNames()
        {
            var c2A = new C2Builder(this.Transaction).WithC2AllorsString("c2A").Build();
            var c2B = new C2Builder(this.Transaction).WithC2AllorsString("c2B").Build();
            var c2C = new C2Builder(this.Transaction).WithC2AllorsString("c2C").Build();

            var c1A = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1A")
                .WithC1C2One2Many(c2A)
                .Build();

            var c1B = new C1Builder(this.Transaction)
                .WithC1AllorsString("c1B")
                .WithC1C2One2Many(c2B)
                .WithC1C2One2Many(c2C)
                .Build();

            this.Transaction.Derive();

            Select.TryParse(this.M.C2, "C1WhereC1C2One2Many", out var select);

            var result = (C1)select.Get(c2A, this.AclsMock.Object, v => true);
            Assert.Equal(result, c1A);

            result = (C1)select.Get(c2B, this.AclsMock.Object, v => true);
            Assert.Equal(result, c1B);
        }
    }
}
