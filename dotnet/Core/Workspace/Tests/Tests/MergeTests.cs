// <copyright file="ChangeSetTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//
// </summary>

namespace Tests.Workspace
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;

    public abstract class MergeTests : Test
    {
        protected MergeTests(Fixture fixture) : base(fixture) { }

        [Fact]
        public async void DatabaseMergeError()
        {
            await this.Login("administrator");

            var session1 = this.Workspace.CreateSession();
            var session2 = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };

            var result = await session1.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            result = await session2.PullAsync(pull);
            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_1.C1AllorsString = "X";
            c1a_2.C1AllorsString = "Y";

            await session2.PushAsync();

            result = await session1.PullAsync(pull);

            Assert.True(result.HasErrors);
            Assert.Single(result.MergeErrors);

            var mergeError = result.MergeErrors.First();

            Assert.Equal(c1a_1.Strategy, mergeError.Strategy);
        }

        [Fact]
        public async Task ResetAfterDatabaseMergeError()
        {
            await this.Login("administrator");

            var session1 = this.Workspace.CreateSession();
            var session2 = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };

            var result = await session1.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            result = await session2.PullAsync(pull);
            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_1.C1AllorsString = "X";
            session1.Checkpoint();
            c1a_2.C1AllorsString = "Y";

            await session2.PushAsync();

            result = await session1.PullAsync(pull);

            Assert.True(result.HasErrors);
            Assert.Equal(c1a_1.Strategy, Assert.Single(result.MergeErrors).Strategy);

            // The checkpoint saw the edit, the pull kept it for the merge error, and the reset discards it.
            c1a_1.Strategy.Reset();
            Assert.Null(c1a_1.C1AllorsString);
            Assert.Empty(session1.Checkpoint().AssociationsByRoleType);
        }
    }
}
