// <copyright file="ExtentTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Memory
{
    using System.Collections.Generic;
    using Adapters;
    using Xunit;

    public class ExtentTest : Adapters.ExtentTest
    {
        private readonly Profile profile = new Profile();

        protected override IProfile Profile => this.profile;

        public override void Dispose() => this.profile.Dispose();

        protected override ITransaction CreateTransaction() => this.profile.CreateTransaction();

        [Fact]
        public void ContainedInReadsTheListOnceForEachEvaluation()
        {
            foreach (var init in this.Inits)
            {
                init();
                this.Populate();
                var m = this.Transaction.Database.Context().M;
                var objects = this.Transaction.Extent(m.C1).ToArray();
                var reads = 0;
                IEnumerable<IObject> ReadObjects()
                {
                    reads++;
                    foreach (var item in objects)
                    {
                        yield return item;
                    }
                }

                var list = ReadObjects();
                var extent = this.Transaction.Extent(m.C1);
                extent.Filter.AddContainedIn(m.C1.C1C1one2one, list)
                    .AddContainedIn(m.C1.C1C1many2manies, list)
                    .AddContainedIn(m.C1.C1sWhereC1C1many2many, list);

                Assert.Equal(0, reads);
                Assert.Equal(3, extent.Count);
                Assert.True(extent.Contains(this.c1B));
                Assert.Equal(1, reads);

                objects = new IObject[] { this.c1D };
                extent.AddSort(m.C1.C1AllorsString);
                Assert.Equal(this.c1D, Assert.Single(extent));
                Assert.Equal(2, reads);
            }
        }
    }
}
