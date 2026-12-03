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

    public class ResetTests : Workspace.WorkspaceResetTests, IClassFixture<Fixture>
    {
        public ResetTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task SessionResetDiscardsAnUnreadableWrite()
        {
            await this.Login("administrator");
            var connection = ((Profile)this.Profile).DatabaseConnection;
            long sourceId;
            using (var transaction = connection.CreateTransaction())
            {
                var source = new C1Builder(transaction).WithC1AllorsString("Original").Build();
                var role = source.M.C1.C1AllorsString;
                var read = new Permissions(transaction).Get(source.M.C1, role, Operations.Read);
                new Roles(transaction).Administrator.RemovePermission(read);
                transaction.Derive();
                transaction.Commit();
                sourceId = source.Id;
            }

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.C1) });
            var sourceObject = result.GetCollection<C1>().Single(v => v.Id == sourceId);
            Assert.False(sourceObject.CanReadC1AllorsString);
            Assert.True(sourceObject.CanWriteC1AllorsString);

            sourceObject.C1AllorsString = "Discarded";
            session.Reset();
            Assert.False(session.HasChanges);

            using (var transaction = connection.CreateTransaction())
            {
                ((Allors.Database.Domain.C1)transaction.Instantiate(sourceId)).Name = "Changed after reset";
                transaction.Commit();
            }

            Assert.False((await session.PushAsync()).HasErrors);
            Assert.True(sourceObject.CanWriteC1AllorsString);

            using var verification = connection.CreateTransaction();
            Assert.Equal("Original", ((Allors.Database.Domain.C1)verification.Instantiate(sourceId)).C1AllorsString);
        }
    }
}
