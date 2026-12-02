// <copyright file="PushTests.cs" company="Allors bv">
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

    public class PushTests : Workspace.PushTests, IClassFixture<Fixture>
    {
        public PushTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task PushAddsToUnreadableCollection()
        {
            await this.Login("administrator");
            var connection = ((Profile)this.Profile).DatabaseConnection;
            long sourceId;
            long hiddenId;
            using (var transaction = connection.CreateTransaction())
            {
                var hidden = new C1Builder(transaction).Build();
                var source = new C1Builder(transaction).WithC1C1Many2Many(hidden).Build();
                var meta = source.M.C1;
                // The Role of the administrator's grant keeps the write permission and loses the read permission.
                var read = new Permissions(transaction).Get(meta, meta.C1C1Many2Manies, Operations.Read);
                new Roles(transaction).Administrator.RemovePermission(read);
                transaction.Derive();
                transaction.Commit();
                sourceId = source.Id;
                hiddenId = hidden.Id;
            }

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.C1) });
            var objects = result.GetCollection<C1>();
            var editing = objects.Single(v => v.Id == sourceId);
            Assert.False(editing.CanReadC1C1Many2Manies);
            Assert.True(editing.CanWriteC1C1Many2Manies);
            Assert.Empty(editing.C1C1Many2Manies);

            var existing = objects.Single(v => v.Name == "c1A");
            var created = session.Create<C1>();
            editing.AddC1C1Many2Many(existing);
            editing.AddC1C1Many2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);

            using var verification = connection.CreateTransaction();
            var persisted = (Allors.Database.Domain.C1)verification.Instantiate(sourceId);
            Assert.Equal(new[] { hiddenId, existing.Id, created.Id }.OrderBy(v => v), persisted.C1C1Many2Manies.Select(v => v.Id).OrderBy(v => v));
        }
    }
}
