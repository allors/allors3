// <copyright file="DatabaseAccessControlListTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain.Tests
{
    using System.Linq;
    using Meta;
    using Xunit;
    using Grant = Domain.Grant;
    using Object = Domain.Object;
    using Permission = Domain.Permission;
    using Role = Domain.Role;

    public class DatabaseAccessControlListsTests : DomainTest, IClassFixture<Fixture>
    {
        public DatabaseAccessControlListsTests(Fixture fixture) : base(fixture) { }

        public override Config Config => new Config { SetupSecurity = true };

        [Fact]
        public void GivenAnAuthenticationPopulationWhenCreatingAnAccessListForGuestThenPermissionIsDenied()
        {
            this.Transaction.Derive();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var guest = new Users(this.Transaction).FindBy(this.M.User.UserName, "guest@example.com");
                var acls = new DatabaseAccessControl(this.Security, guest);
                foreach (Object aco in (IObject[])session.Extent(this.M.Organisation))
                {
                    // When
                    var accessList = acls[aco];

                    // Then
                    Assert.False(accessList.CanExecute(this.M.Organisation.JustDoIt));
                }

                session.Rollback();
            }
        }

        [Fact]
        public void GivenAUserAndAnAccessControlledObjectWhenGettingTheAccessListThenUserHasAccessToThePermissionsInTheRole()
        {
            var permission = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(permission).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            new GrantBuilder(this.Transaction).WithSubject(person).WithRole(role).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                this.Transaction.Derive();

                Assert.False(this.Transaction.Derive(false).HasErrors);

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.True(acl.CanRead(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Fact]
        public void GivenAUserGroupAndAnAccessControlledObjectWhenGettingTheAccessListThenUserHasAccessToThePermissionsInTheRole()
        {
            var permission = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(permission).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            new UserGroupBuilder(this.Transaction).WithName("Group").WithMember(person).Build();

            new GrantBuilder(this.Transaction).WithSubject(person).WithRole(role).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                Assert.False(this.Transaction.Derive(false).HasErrors);

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.True(acl.CanRead(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Fact]
        public void GivenAnotherUserAndAnAccessControlledObjectWhenGettingTheAccessListThenUserHasAccessToThePermissionsInTheRole()
        {
            var readOrganisationName = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var databaseRole = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(readOrganisationName).Build();

            Assert.False(this.Transaction.Derive(false).HasErrors);

            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var anotherPerson = new PersonBuilder(this.Transaction).WithFirstName("Jane").WithLastName("Doe").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            new GrantBuilder(this.Transaction).WithSubject(anotherPerson).WithRole(databaseRole).Build();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var role = (Role)session.Instantiate(new Roles(this.Transaction).FindBy(this.M.Role.Name, "Role"));
                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                Assert.False(this.Transaction.Derive(false).HasErrors);

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.False(acl.CanRead(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Fact]
        public void GivenAnotherUserGroupAndAnAccessControlledObjectWhenGettingTheAccessListThenUserHasAccessToThePermissionsInTheRole()
        {
            var readOrganisationName = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var databaseRole = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(readOrganisationName).Build();

            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            new UserGroupBuilder(this.Transaction).WithName("Group").WithMember(person).Build();
            var anotherUserGroup = new UserGroupBuilder(this.Transaction).WithName("AnotherGroup").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            new GrantBuilder(this.Transaction).WithSubjectGroup(anotherUserGroup).WithRole(databaseRole).Build();

            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var role = (Role)session.Instantiate(new Roles(this.Transaction).FindBy(this.M.Role.Name, "Role"));
                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                Assert.False(this.Transaction.Derive(false).HasErrors);

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.False(acl.CanRead(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Fact]
        public void GivenAnAccessListWhenRemovingUserFromACLThenUserHasNoAccessToThePermissionsInTheRole()
        {
            var permission = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(permission).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var person2 = new PersonBuilder(this.Transaction).WithFirstName("Jane").WithLastName("Doe").Build();
            new GrantBuilder(this.Transaction).WithSubject(person).WithRole(role).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                this.Transaction.Derive();

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                accessControl.RemoveSubject(person);
                accessControl.AddSubject(person2);

                this.Transaction.Derive();
                this.Transaction.Commit();

                acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.False(acl.CanRead(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Fact]
        public void Revocations()
        {
            var writeOrganisationName = this.FindPermission(this.M.Organisation.Name, Operations.Write);
            var databaseRole = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(writeOrganisationName).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            new GrantBuilder(this.Transaction).WithRole(databaseRole).WithSubject(person).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            foreach (var session in new[] { this.Transaction })
            {
                session.Commit();

                var organisation = new OrganisationBuilder(session).WithName("Organisation").Build();

                var token = new SecurityTokenBuilder(session).Build();
                organisation.AddSecurityToken(token);

                var role = (Role)session.Instantiate(new Roles(this.Transaction).FindBy(this.M.Role.Name, "Role"));
                var accessControl = (Grant)session.Instantiate(role.GrantsWhereRole.First());
                token.AddGrant(accessControl);

                Assert.False(this.Transaction.Derive(false).HasErrors);

                var acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.True(acl.CanWrite(this.M.Organisation.Name));

                var revocation = new RevocationBuilder(this.Transaction).WithDeniedPermission(writeOrganisationName).Build();

                organisation.AddRevocation(revocation);

                acl = new DatabaseAccessControl(this.Security, person)[organisation];

                Assert.False(acl.CanWrite(this.M.Organisation.Name));

                session.Rollback();
            }
        }

        [Theory]
        [InlineData(Operations.Read, false)]
        [InlineData(Operations.Read, true)]
        [InlineData(Operations.Create, false)]
        [InlineData(Operations.Create, true)]
        public void RevocationWithInvalidPermission(Operations operation, bool workspace)
        {
            var invalid = operation == Operations.Read
                ? this.FindPermission(this.M.Organisation.Name, Operations.Read)
                : (Permission)this.Transaction.Instantiate(this.M.Organisation.CreatePermissionId);
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var organisation = new OrganisationBuilder(this.Transaction).WithName("Organisation").Build();

            // Without a derivation nothing refuses this revocation, as in a database that an earlier version wrote.
            var revocation = new RevocationBuilder(this.Transaction).WithDeniedPermission(invalid).Build();
            organisation.AddRevocation(revocation);
            this.Transaction.Commit();

            Database.Security.IAccessControlList GetAcl() => workspace
                ? new global::Allors.Database.Configuration.WorkspaceAclsService(this.Security, new global::Allors.Database.Configuration.WorkspaceMask(this.M), person).Create("Default")[organisation]
                : new DatabaseAccessControl(this.Security, person)[organisation];

            var message = operation.ToString().ToLowerInvariant() + " permission";
            Assert.Contains(message, Assert.Throws<global::System.InvalidOperationException>(() => GetAcl()).Message);

            revocation.RemoveDeniedPermission(invalid);
            Assert.NotNull(GetAcl());
            this.Transaction.Rollback();

            Assert.Contains(message, Assert.Throws<global::System.InvalidOperationException>(() => GetAcl()).Message);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void GrantChangedInTransaction(bool workspace)
        {
            var readName = this.FindPermission(this.M.Organisation.Name, Operations.Read);
            var writeName = this.FindPermission(this.M.Organisation.Name, Operations.Write);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(readName).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var grant = new GrantBuilder(this.Transaction).WithRole(role).WithSubject(person).Build();
            var token = new SecurityTokenBuilder(this.Transaction).Build();
            token.AddGrant(grant);
            var organisation = new OrganisationBuilder(this.Transaction).WithName("Organisation").Build();
            organisation.AddSecurityToken(token);
            this.Transaction.Derive();
            this.Transaction.Commit();

            // The role gets the write permission, which is not committed.
            role.AddPermission(writeName);
            this.Transaction.Derive();

            Assert.True(this.CanWriteName(this.Transaction, person, organisation, workspace));

            // Another transaction does not get the change through the security service.
            if (this.HasIsolatedTransactions)
            {
                using var other = this.Transaction.Database.CreateTransaction();
                Assert.False(this.CanWriteName(other, person, organisation, workspace));

                if (workspace)
                {
                    var otherPerson = (Database.Security.IUser)other.Instantiate(person.Id);
                    var otherGrant = (Grant)other.Instantiate(grant.Id);
                    var committed = Assert.Single(this.Security.GetVersionedGrants(other, otherPerson, new[] { grant }, "Default"));
                    Assert.DoesNotContain(writeName.Id, committed.PermissionSet);

                    var changed = Assert.Single(this.Security.GetVersionedGrants(this.Transaction, person, new[] { otherGrant }, "Default"));
                    Assert.Contains(writeName.Id, changed.PermissionSet);
                }
            }

            // And a rollback does not leave it behind.
            this.Transaction.Rollback();

            Assert.False(this.CanWriteName(this.Transaction, person, organisation, workspace));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SecurityTokenChangedInTransaction(bool workspace)
        {
            var writeName = this.FindPermission(this.M.Organisation.Name, Operations.Write);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(writeName).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var grant = new GrantBuilder(this.Transaction).WithRole(role).WithSubject(person).Build();
            var token = new SecurityTokenBuilder(this.Transaction).Build();
            var organisation = new OrganisationBuilder(this.Transaction).WithName("Organisation").Build();
            organisation.AddSecurityToken(token);
            this.Transaction.Derive();
            this.Transaction.Commit();

            // The security token gets the grant, which is not committed.
            token.AddGrant(grant);

            Assert.True(this.CanWriteName(this.Transaction, person, organisation, workspace));

            if (this.HasIsolatedTransactions)
            {
                using var other = this.Transaction.Database.CreateTransaction();
                Assert.False(this.CanWriteName(other, person, organisation, workspace));
            }

            this.Transaction.Rollback();

            Assert.False(this.CanWriteName(this.Transaction, person, organisation, workspace));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RevocationChangedInTransaction(bool workspace)
        {
            var writeName = this.FindPermission(this.M.Organisation.Name, Operations.Write);
            var writeOwner = this.FindPermission(this.M.Organisation.Owner, Operations.Write);
            var role = new RoleBuilder(this.Transaction).WithName("Role").WithPermission(writeName).Build();
            var person = new PersonBuilder(this.Transaction).WithFirstName("John").WithLastName("Doe").Build();
            var grant = new GrantBuilder(this.Transaction).WithRole(role).WithSubject(person).Build();
            var token = new SecurityTokenBuilder(this.Transaction).Build();
            token.AddGrant(grant);
            var organisation = new OrganisationBuilder(this.Transaction).WithName("Organisation").Build();
            organisation.AddSecurityToken(token);
            var revocation = new RevocationBuilder(this.Transaction).WithDeniedPermission(writeOwner).Build();
            organisation.AddRevocation(revocation);
            this.Transaction.Derive();
            this.Transaction.Commit();

            // The revocation denies the write, which is not committed.
            revocation.AddDeniedPermission(writeName);

            Assert.False(this.CanWriteName(this.Transaction, person, organisation, workspace));

            if (this.HasIsolatedTransactions)
            {
                using var other = this.Transaction.Database.CreateTransaction();
                Assert.True(this.CanWriteName(other, person, organisation, workspace));
            }

            this.Transaction.Rollback();

            Assert.True(this.CanWriteName(this.Transaction, person, organisation, workspace));

            // The same holds once the security service has seen the committed revocation.
            revocation.AddDeniedPermission(writeName);

            Assert.False(this.CanWriteName(this.Transaction, person, organisation, workspace));

            this.Transaction.Rollback();

            Assert.True(this.CanWriteName(this.Transaction, person, organisation, workspace));
        }

        // The Memory adapter keeps one state for all its transactions: only a database server isolates them.
        private bool HasIsolatedTransactions => this.Transaction.Database is not global::Allors.Database.Adapters.Memory.Database;

        private bool CanWriteName(ITransaction transaction, IObject person, IObject organisation, bool workspace)
        {
            var user = (Database.Security.IUser)transaction.Instantiate(person.Id);
            Database.Security.IAccessControl acls = workspace
                ? new global::Allors.Database.Configuration.WorkspaceAclsService(this.Security, new global::Allors.Database.Configuration.WorkspaceMask(this.M), user).Create("Default")
                : new DatabaseAccessControl(this.Security, user);

            return acls[transaction.Instantiate(organisation.Id)].CanWrite(this.M.Organisation.Name);
        }

        private Permission FindPermission(IRoleType roleType, Operations operation)
        {
            var objectType = (Class)roleType.AssociationType.ObjectType;
            return new Permissions(this.Transaction).Get(objectType, roleType, operation);
        }
    }
}
