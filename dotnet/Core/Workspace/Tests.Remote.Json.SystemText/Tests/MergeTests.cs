// <copyright file="PullTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Remote
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;

    public class MergeTests : Workspace.MergeTests, IClassFixture<Fixture>
    {
        public MergeTests(Fixture fixture) : base(fixture) => this.Profile = new Profile();

        public override IProfile Profile { get; }

        [Fact]
        public async Task CollectionAdditionSurvivesChangeOfVisibleTargets()
        {
            await this.Login("collectionwriter");
            var session = this.Workspace.CreateSession();
            var result = await session.PullAsync(new Pull
            {
                Extent = new Filter(this.M.TrimFrom)
                {
                    Predicate = new Equals(this.M.TrimFrom.Name) { Value = "Untrimmed2" }
                }
            });
            var source = Assert.Single(result.GetCollection<TrimFrom>());
            Assert.True(source.CanReadMany2Manies);
            Assert.Empty(source.Many2Manies);
            var added = session.Create<TrimTo>();
            source.AddMany2Many(added);

            await this.Login("administrator");
            var targets = new Pull { Extent = new Filter(this.M.TrimTo) };
            var refresh = new Pull { Object = source };
            Assert.False((await session.PullAsync(targets, refresh)).HasErrors);
            var original = Assert.Single(source.Many2Manies.Where(v => v != added));
            Assert.Contains(added, source.Many2Manies);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(targets, refresh)).HasErrors);
            Assert.Contains(original, source.Many2Manies);
            Assert.Contains(added, source.Many2Manies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task CollectionEditsSurviveChangeOfReadAccess(bool pullBeforePush)
        {
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1C");
            var removed = objects.Single(v => v.Name == "c1B");
            var version = source.Strategy.Version;
            source.RemoveC1C1Many2Many(removed);

            await this.Login("collectionwriter");
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(version, source.Strategy.Version);
            Assert.False(source.CanReadC1C1Many2Manies);
            var diff = Assert.IsType<ICompositesDiff>(Assert.Single(source.Strategy.Diff()), exactMatch: false);
            Assert.Empty(diff.ChangedRoles);

            Assert.False(removed.CanReadC1C1Many2Manies);
            Assert.True(removed.CanWriteC1C1Many2Manies);
            removed.AddC1C1Many2Many(source);

            await this.Login("administrator");
            if (pullBeforePush)
            {
                Assert.False((await session.PullAsync(pull)).HasErrors);
                AssertMembers();
            }

            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);
            AssertMembers();

            void AssertMembers()
            {
                Assert.Equal(source, Assert.Single(source.C1C1Many2Manies));
                Assert.Equal(new[] { removed.Id, source.Id }.OrderBy(v => v),
                    removed.C1C1Many2Manies.Select(v => v.Id).OrderBy(v => v));
            }
        }
    }
}
