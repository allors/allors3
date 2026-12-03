// <copyright file="DerivationTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Database.Domain;
    using Allors.Workspace.Data;
    using Xunit;
    using Denied = Allors.Workspace.Domain.Denied;

    public class ChangeSetTests : Workspace.ChangeSetTests, IClassFixture<Fixture>
    {
        public ChangeSetTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task ChangeSetAfterReadAccessChanges()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.Denied) };
            var denied = Assert.Single((await session.PullAsync(pull)).GetCollection<Denied>());
            var roleType = this.M.Denied.DefaultWorkspaceProperty;
            var version = denied.Strategy.Version;
            Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
            session.Checkpoint();

            using var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction();
            var databaseObject = (Allors.Database.Domain.Denied)transaction.Instantiate(denied.Id);
            var meta = databaseObject.M.Denied;
            // The Role of the administrator's grant loses the read permission.
            var read = new Permissions(transaction).Get(meta, meta.DefaultWorkspaceProperty, Operations.Read);
            var administrator = new Roles(transaction).Administrator;
            administrator.RemovePermission(read);
            transaction.Derive();
            transaction.Commit();

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(version, denied.Strategy.Version);
            Assert.Null(denied.DefaultWorkspaceProperty);
            Assert.Same(denied.Strategy, Assert.Single(session.Checkpoint().AssociationsByRoleType[roleType]));

            administrator.AddPermission(read);
            transaction.Derive();
            transaction.Commit();

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(version, denied.Strategy.Version);
            Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
            Assert.Same(denied.Strategy, Assert.Single(session.Checkpoint().AssociationsByRoleType[roleType]));
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Empty(session.Checkpoint().AssociationsByRoleType);
        }
    }
}
