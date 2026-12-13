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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PushAddsToUnreadableCollection(bool revokeDuringEdit)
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
                var read = new Permissions(transaction).Get(meta, meta.C1C1Many2Manies, Operations.Read);
                var revocation = new RevocationBuilder(transaction).Build();
                if (!revokeDuringEdit)
                {
                    revocation.AddDeniedPermission(read);
                }

                source.AddRevocation(revocation);
                transaction.Derive();
                transaction.Commit();
                sourceId = source.Id;
                hiddenId = hidden.Id;
            }

            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.C1) });
            var objects = result.GetCollection<C1>();
            var editing = objects.Single(v => v.Id == sourceId);
            if (revokeDuringEdit)
            {
                editing.RemoveC1C1Many2Many(editing.C1C1Many2Manies.Single());
                using var transaction = connection.CreateTransaction();
                var source = (Allors.Database.Domain.C1)transaction.Instantiate(sourceId);
                var read = new Permissions(transaction).Get(source.M.C1, source.M.C1.C1C1Many2Manies, Operations.Read);
                source.Revocations.Single().AddDeniedPermission(read);
                transaction.Commit();
                await session.PullAsync(new Pull { ObjectId = sourceId });
            }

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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PushChangesCollectionWithMaskedMember(bool revealBeforePush)
        {
            await this.Login("administrator");
            var connection = ((Profile)this.Profile).DatabaseConnection;
            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull
            {
                Extent = new Filter(this.M.TrimFrom),
                Results = new[] { new Result { Include = new[] { new Node(this.M.TrimFrom.Many2Manies) } } },
            });
            var sources = result.GetCollection<Allors.Workspace.Domain.TrimFrom>();
            var editing = sources.Single(v => v.Name == "Untrimmed1");
            var shown = sources.Single(v => v.Name == "Untrimmed2").Many2Manies.Single();
            Assert.True(editing.CanReadMany2Manies);
            Assert.Empty(editing.Many2Manies);

            long hiddenId;
            using (var transaction = connection.CreateTransaction())
            {
                hiddenId = ((TrimFrom)transaction.Instantiate(editing.Id)).Many2Manies.Single().Id;
            }

            editing.AddMany2Many(shown);
            if (revealBeforePush)
            {
                using var transaction = connection.CreateTransaction();
                var hidden = (TrimTo)transaction.Instantiate(hiddenId);
                hidden.RemoveRevocation(hidden.Revocations.Single());
                transaction.Derive();
                transaction.Commit();
                await session.PullAsync(new Pull { ObjectId = editing.Id, Results = new[] { new Result { Include = new[] { new Node(this.M.TrimFrom.Many2Manies) } } } });
            }

            Assert.False((await session.PushAsync()).HasErrors);
            using (var transaction = connection.CreateTransaction())
            {
                var persisted = (TrimFrom)transaction.Instantiate(editing.Id);
                Assert.Equal(new[] { hiddenId, shown.Id }.OrderBy(v => v), persisted.Many2Manies.Select(v => v.Id).OrderBy(v => v));
            }

            await session.PullAsync(new Pull { ObjectId = editing.Id });
            editing.RemoveMany2Many(shown);
            Assert.False((await session.PushAsync()).HasErrors);
            using var verification = connection.CreateTransaction();
            Assert.Equal(hiddenId, ((TrimFrom)verification.Instantiate(editing.Id)).Many2Manies.Single().Id);
        }
    }
}
