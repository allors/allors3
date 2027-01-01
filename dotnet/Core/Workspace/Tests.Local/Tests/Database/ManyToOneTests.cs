// <copyright file="Many2OneTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.DatabaseAssociation.DatabaseRelation.DatabaseRole.Local
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Database.Domain;
    using Allors.Workspace.Data;
    using Workspace.Local;
    using Xunit;
    using C1 = Allors.Workspace.Domain.C1;

    public class ManyToOneTests : DatabaseRole.ManyToOneTests, IClassFixture<Fixture>
    {
        public ManyToOneTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task RemoveUnreadableRole()
        {
            await this.Login("administrator");
            var connection = ((Profile)this.Profile).DatabaseConnection;
            long sourceId;
            using (var transaction = connection.CreateTransaction())
            {
                var target = new C1Builder(transaction).Build();
                var source = new C1Builder(transaction).WithC1C1Many2One(target).Build();
                var meta = source.M.C1;
                // The Role of the administrator's grant keeps the write permission and loses the read permission.
                var read = new Permissions(transaction).Get(meta, meta.C1C1Many2One, Operations.Read);
                new Roles(transaction).Administrator.RemovePermission(read);
                transaction.Derive();
                transaction.Commit();
                sourceId = source.Id;
            }

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.C1) });
            var editing = result.GetCollection<C1>().Single(v => v.Id == sourceId);
            Assert.False(editing.CanReadC1C1Many2One);
            Assert.True(editing.CanWriteC1C1Many2One);
            editing.RemoveC1C1Many2One();
            Assert.False((await session.PushAsync()).HasErrors);

            using var verification = connection.CreateTransaction();
            Assert.Null(((Allors.Database.Domain.C1)verification.Instantiate(sourceId)).C1C1Many2One);
        }
    }
}
