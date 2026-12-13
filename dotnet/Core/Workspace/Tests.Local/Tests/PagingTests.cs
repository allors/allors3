// <copyright file="PagingTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Database.Domain;
    using Allors.Workspace.Data;
    using Xunit;
    using I12 = Allors.Workspace.Domain.I12;
    using WorkspaceTrimFrom = Allors.Workspace.Domain.TrimFrom;

    public class PagingTests : Workspace.PagingTests, IClassFixture<Fixture>
    {
        public PagingTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(2, 0)]
        [InlineData(0, 1)]
        public async Task TakeChecksReadPermissionOnlyUntilThePageIsFull(int skip, int take)
        {
            await this.Login("administrator");

            var filter = new Filter(this.M.I12) { Sorting = new[] { new Sort(this.M.I12.Order) } };
            var all = (Allors.Workspace.Adapters.Local.Pull)await this.Workspace.CreateSession().PullAsync(new Pull { Extent = filter });
            Assert.True(all.DatabaseObjects.Count > take);

            var pull = new Pull { Extent = filter, Results = new[] { new Result { Skip = skip, Take = take } } };
            var page = (Allors.Workspace.Adapters.Local.Pull)await this.Workspace.CreateSession().PullAsync(pull);
            Assert.Equal(take, all.DatabaseObjects.Count(page.AccessControl.HasCachedAccessControlList));
        }

        [Fact]
        public async Task TakeAfterAMaskedObject()
        {
            await this.Login("administrator");
            using var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction();
            var candidates = transaction.Extent<TrimFrom>().ToArray().OrderBy(v => v.Name).ToArray();
            var meta = transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().TrimFrom;
            transaction.Database.Services.Get<IWorkspaceMask>().GetMasks("Default")[meta] = meta.Many2One;
            var permission = new Permissions(transaction).Get(meta, meta.Many2One, Allors.Operations.Read);
            foreach (var candidate in candidates)
            {
                candidate.RemoveRevocations();
            }

            // Name remains readable on all four candidates. The mask skips the first, and the next two fill the page.
            candidates[0].AddRevocation(new RevocationBuilder(transaction).WithDeniedPermission(permission).Build());
            transaction.Derive();
            transaction.Commit();
            var filter = new Filter(this.M.TrimFrom) { Sorting = new[] { new Sort(this.M.TrimFrom.Name) } };
            var pull = new Pull { Extent = filter, Results = new[] { new Result { Take = 2 } } };
            var page = (Allors.Workspace.Adapters.Local.Pull)await this.Workspace.CreateSession().PullAsync(pull);
            Assert.Collection(page.GetCollection<WorkspaceTrimFrom>(),
                first => Assert.Equal("Trimmed2", first.Name),
                second => Assert.Equal("Untrimmed1", second.Name));
            Assert.False(page.AccessControl.HasCachedAccessControlList(candidates[3]));
        }

        [Fact]
        public async Task TakeToTheEndAfterSkip()
        {
            await this.Login("administrator");

            // A skip and a take whose sum passes the largest integer give a page that runs to the end of the extent.
            var all = (await this.Workspace.CreateSession().PullAsync(new Pull { Extent = new Filter(this.M.I12) })).GetCollection<I12>();
            var pull = new Pull { Extent = new Filter(this.M.I12), Results = new[] { new Result { Skip = 1, Take = int.MaxValue } } };
            var page = (await this.Workspace.CreateSession().PullAsync(pull)).GetCollection<I12>();

            Assert.True(all.Length > 1);
            Assert.Equal(all.Length - 1, page.Length);

            // Skip treats a negative count as zero when taking the page.
            pull.Results[0].Skip = -1;
            pull.Results[0].Take = 2;
            page = (await this.Workspace.CreateSession().PullAsync(pull)).GetCollection<I12>();
            Assert.Equal(2, page.Length);
        }
    }
}
