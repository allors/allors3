// <copyright file="MethodTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Database.Domain;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Xunit;
    using Denied = Allors.Workspace.Domain.Denied;

    public class SecurityTests : Workspace.SecurityTests, IClassFixture<Fixture>
    {
        public SecurityTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Theory]
        [InlineData("fresh connection")]
        [InlineData("cached record")]
        [InlineData("pending edit")]
        [InlineData("conflicting edit")]
        [InlineData("write-only conflicting edit")]
        public async Task ChangedRevocation(string scenario)
        {
            var conflict = scenario == "conflicting edit";
            var editBeforeRevocation = scenario == "pending edit" || conflict;

            // A second Denied object keeps the permission to read the role.
            long otherId;
            using (var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction())
            {
                otherId = new DeniedBuilder(transaction).WithDefaultWorkspaceProperty("OtherProp").Build().Id;
                transaction.Derive();
                transaction.Commit();
            }

            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.Denied) };
            var denied = (await session.PullAsync(pull)).GetCollection<Denied>().Single(v => v.Id != otherId);
            var version = denied.Strategy.Version;
            Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
            Assert.False(denied.CanWriteDefaultWorkspaceProperty);

            using (var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction())
            {
                var databaseObject = (Allors.Database.Domain.Denied)transaction.Instantiate(denied.Id);
                var meta = databaseObject.M.Denied;
                var permissions = new Permissions(transaction);
                var write = permissions.Get(meta, meta.DefaultWorkspaceProperty, Operations.Write);
                var read = permissions.Get(meta, meta.DefaultWorkspaceProperty, Operations.Read);
                var revocation = databaseObject.Revocations.Single(v => v.DeniedPermissions.Contains(write));
                revocation.RemoveDeniedPermission(write);
                if (editBeforeRevocation)
                {
                    transaction.Commit();
                    Assert.False((await session.PullAsync(pull)).HasErrors);
                    Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
                    Assert.True(denied.CanWriteDefaultWorkspaceProperty);
                    denied.DefaultWorkspaceProperty = "Changed";
                }

                if (conflict)
                {
                    databaseObject.DefaultWorkspaceProperty = "Database change";
                }

                revocation.AddDeniedPermission(read);

                // The other object changes as well, so that the next pull rebuilds both records.
                ((Allors.Database.Domain.Denied)transaction.Instantiate(otherId)).DefaultWorkspaceProperty = "OtherChanged";
                transaction.Commit();
            }

            if (scenario == "fresh connection")
            {
                session = this.Profile.CreateExclusiveWorkspace().CreateSession();
            }

            var result = await session.PullAsync(pull);
            Assert.Equal(conflict, result.HasErrors);
            if (conflict)
            {
                Assert.Same(denied.Strategy, Assert.Single(result.MergeErrors).Strategy);
                Assert.Equal(version, denied.Strategy.Version);
            }

            var denieds = result.GetCollection<Denied>();
            Assert.Equal("OtherChanged", denieds.Single(v => v.Id == otherId).DefaultWorkspaceProperty);
            denied = denieds.Single(v => v.Id != otherId);
            Assert.False(denied.CanReadDefaultWorkspaceProperty);
            Assert.Null(denied.DefaultWorkspaceProperty);
            Assert.True(denied.CanWriteDefaultWorkspaceProperty);

            if (!editBeforeRevocation)
            {
                denied.DefaultWorkspaceProperty = "Changed";
            }

            var diff = Assert.IsType<IUnitDiff>(Assert.Single(denied.Strategy.Diff()), exactMatch: false);
            Assert.Null(diff.OriginalRole);
            Assert.Equal("Changed", diff.ChangedRole);

            if (scenario == "write-only conflicting edit")
            {
                using var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction();
                var databaseObject = (Allors.Database.Domain.Denied)transaction.Instantiate(denied.Id);
                databaseObject.DefaultWorkspaceProperty = "Concurrent change";
                transaction.Commit();
            }

            if (conflict || scenario == "write-only conflicting edit")
            {
                Assert.Same(denied.Strategy, Assert.Single((await session.PullAsync(pull)).MergeErrors).Strategy);
                Assert.Equal(version, denied.Strategy.Version);
                denied.Strategy.Reset();
                Assert.Null(denied.DefaultWorkspaceProperty);
                Assert.False((await session.PullAsync(pull)).HasErrors);
            }
        }
    }
}
