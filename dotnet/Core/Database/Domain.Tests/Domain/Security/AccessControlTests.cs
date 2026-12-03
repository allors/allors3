// <copyright file="AccessControlTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the AccessControlTests type.</summary>

namespace Allors.Database.Domain.Tests
{
    using System.Collections;
    using Configuration.Derivations.Default;
    using Xunit;

    public class AccessControlTests : DomainTest, IClassFixture<Fixture>
    {
        public AccessControlTests(Fixture fixture) : base(fixture) { }

        public override Config Config => new Config { SetupSecurity = true };

        [Fact]
        public void GivenNoAccessControlWhenCreatingAnAccessControlWithoutARoleThenAccessControlIsInvalid()
        {
            var userGroup = new UserGroupBuilder(this.Transaction).WithName("UserGroup").Build();
            var securityToken = new SecurityTokenBuilder(this.Transaction).Build();

            securityToken.AddGrant(new GrantBuilder(this.Transaction)
                .WithSubjectGroup(userGroup)
                .Build());

            var validation = this.Transaction.Derive(false);

            Assert.True(validation.HasErrors);
            Assert.Single(validation.Errors);

            var derivationError = validation.Errors[0];

            Assert.Single(derivationError.Relations);
            Assert.Equal(typeof(DerivationErrorRequired), derivationError.GetType());
            Assert.Equal(this.M.Grant.Role.RelationType, derivationError.Relations[0].RelationType);
        }

        [Fact]
        public void GivenNoAccessControlWhenCreatingAAccessControlWithoutAUserOrUserGroupThenAccessControlIsInvalid()
        {
            var securityToken = new SecurityTokenBuilder(this.Transaction).Build();
            var role = new RoleBuilder(this.Transaction).WithName("Role").Build();

            securityToken.AddGrant(
            new GrantBuilder(this.Transaction)
                .WithRole(role)
                .Build());

            var validation = this.Transaction.Derive(false);

            Assert.True(validation.HasErrors);
            Assert.Single(validation.Errors);

            var derivationError = validation.Errors[0];

            Assert.Equal(2, derivationError.Relations.Length);
            Assert.Equal(typeof(DerivationErrorAtLeastOne), derivationError.GetType());
            Assert.True(new ArrayList(derivationError.RoleTypes).Contains(this.M.Grant.Subjects));
            Assert.True(new ArrayList(derivationError.RoleTypes).Contains(this.M.Grant.SubjectGroups));
        }

        [Theory]
        [InlineData(Operations.Read)]
        [InlineData(Operations.Create)]
        public void GivenARevocationWhenItDeniesAnInvalidPermissionThenRevocationIsInvalid(Operations operation)
        {
            var m = this.M;
            var permissions = new Permissions(this.Transaction);

            // A revocation can deny a write and an execute.
            var revocation = new RevocationBuilder(this.Transaction)
                .WithDeniedPermission(permissions.Get(m.Organisation, m.Organisation.Name, Operations.Write))
                .WithDeniedPermission(permissions.Get(m.Organisation, m.Organisation.JustDoIt))
                .Build();

            Assert.False(this.Transaction.Derive(false).HasErrors);

            var invalid = operation == Operations.Read
                ? permissions.Get(m.Organisation, m.Organisation.Name, Operations.Read)
                : (Permission)this.Transaction.Instantiate(m.Organisation.CreatePermissionId);
            revocation.AddDeniedPermission(invalid);

            var validation = this.Transaction.Derive(false);

            Assert.True(validation.HasErrors);

            var derivationError = Assert.Single(validation.Errors);

            Assert.Equal(m.Revocation.DeniedPermissions.RelationType, Assert.Single(derivationError.Relations).RelationType);
            Assert.Contains(operation.ToString().ToLowerInvariant() + " permission", derivationError.Message);
        }
    }
}
