// <copyright file="PagingTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Database.Adapters.Sql;
    using Allors.Database.Adapters.Sql.Tracing;
    using Allors.Database.Domain;
    using Allors.Workspace.Data;
    using MetaPopulation = Allors.Database.Meta.MetaPopulation;
    using Xunit;
    using I12 = Allors.Workspace.Domain.I12;
    using WorkspaceTrimFrom = Allors.Workspace.Domain.TrimFrom;

    public class PagingTests : Workspace.PagingTests, IClassFixture<Fixture>
    {
        public PagingTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Fact]
        public async Task TakeWithoutPredicateOrSort()
        {
            var profile = (Profile)this.Profile;
            if (profile.Database is not Database database)
            {
                return;
            }

            await this.Login("administrator");
            var m = profile.Database.Services.Get<MetaPopulation>();
            using var transaction = profile.Database.CreateTransaction();
            var candidates = transaction.Extent(m.I12).Select(v => v.Id).ToHashSet();
            Assert.True(candidates.Count > 1);

            var prefetched = new HashSet<long>();
            database.Sink = new Sink
            {
                PostOnAfter = e =>
                {
                    if (e is SqlPrefetchCompositesRoleRelationTableEvent read && read.RoleType == m.Object.SecurityTokens)
                    {
                        prefetched.UnionWith(read.Associations.Select(v => v.ObjectId));
                    }
                },
            };

            var pull = new Pull { Extent = new Filter(this.M.I12), Results = new[] { new Result { Take = 1 } } };
            var result = await this.Workspace.CreateSession().PullAsync(pull);
            var item = Assert.Single(result.GetCollection<I12>());
            candidates.Remove(item.Id);
            Assert.DoesNotContain(prefetched, candidates.Contains);
        }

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
        public async Task TakeAcrossMaskedObjectsReadsSecurityInBatches()
        {
            var profile = (Profile)this.Profile;
            if (profile.Database is not Database database)
            {
                return;
            }

            await this.Login("administrator");
            const int take = 8;
            var m = database.Services.Get<MetaPopulation>();
            using var transaction = profile.DatabaseConnection.CreateTransaction();
            for (var i = 0; i < take * 4; i++)
            {
                new TrimFromBuilder(transaction).WithName($"Candidate {i}").Build();
            }

            // Leave the page one object short, so it must check every candidate in the unsorted extent.
            var candidates = transaction.Extent<TrimFrom>().ToArray();
            var visible = candidates.Take(take - 1).Select(v => v.Id).ToHashSet();
            var permission = new Permissions(transaction).Get(m.TrimFrom, m.TrimFrom.Name, Allors.Operations.Read);
            var revocation = new RevocationBuilder(transaction).WithDeniedPermission(permission).Build();
            foreach (var candidate in candidates)
            {
                candidate.RemoveRevocations();
                if (!visible.Contains(candidate.Id))
                {
                    candidate.AddRevocation(revocation);
                }
            }

            transaction.Derive();
            transaction.Commit();
            var ids = candidates.Select(v => v.Id).ToHashSet();
            var reads = 0;
            database.Sink = new Sink
            {
                PostOnAfter = e =>
                {
                    if (e is SqlPrefetchCompositesRoleRelationTableEvent read && read.RoleType == m.Object.SecurityTokens &&
                        read.Associations.Any(v => ids.Contains(v.ObjectId)))
                    {
                        reads++;
                    }
                },
            };

            var pull = new Pull { Extent = new Filter(this.M.TrimFrom), Results = new[] { new Result { Take = take } } };
            var page = await this.Workspace.CreateSession().PullAsync(pull);
            Assert.Equal(visible.Order(), page.GetCollection<WorkspaceTrimFrom>().Select(v => v.Id).Order());
            Assert.InRange(reads, 1, (candidates.Length + take - 1) / take);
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
