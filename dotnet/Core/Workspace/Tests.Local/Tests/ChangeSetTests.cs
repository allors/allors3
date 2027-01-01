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
    using C1 = Allors.Workspace.Domain.C1;
    using Denied = Allors.Workspace.Domain.Denied;

    public class ChangeSetTests : Workspace.ChangeSetTests, IClassFixture<Fixture>
    {
        public ChangeSetTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task ChangeSetLeavesOutAnEditOfAnUnreadableRole()
        {
            await this.Login("administrator");
            var connection = ((Profile)this.Profile).DatabaseConnection;
            long sourceId;
            using (var transaction = connection.CreateTransaction())
            {
                var source = new C1Builder(transaction).WithC1AllorsString("Original").Build();
                var meta = source.M.C1;
                // The Role of the administrator's grant keeps the write permission and loses the read permission.
                var read = new Permissions(transaction).Get(meta, meta.C1AllorsString, Operations.Read);
                new Roles(transaction).Administrator.RemovePermission(read);
                transaction.Derive();
                transaction.Commit();
                sourceId = source.Id;
            }

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.C1) });
            var editing = result.GetCollection<C1>().Single(v => v.Id == sourceId);
            Assert.False(editing.CanReadC1AllorsString);
            Assert.True(editing.CanWriteC1AllorsString);
            session.Checkpoint();

            editing.C1AllorsString = "Edited";

            // The session shows the role as empty, with and without the edit.
            Assert.Null(editing.C1AllorsString);
            Assert.True(session.HasChanges);
            Assert.False(session.Checkpoint().AssociationsByRoleType.ContainsKey(this.M.C1.C1AllorsString));

            Assert.False((await session.PushAsync()).HasErrors);

            using var verification = connection.CreateTransaction();
            Assert.Equal("Edited", ((Allors.Database.Domain.C1)verification.Instantiate(sourceId)).C1AllorsString);
        }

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
