// <copyright file="ChangesTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System;
    using Xunit;
    using C1 = Domain.C1;
    using C2 = Domain.C2;

    public abstract class ChangesTest : Adapters.ChangesTest
    {
        [Fact]
        public void ChangingOneAssociationDoesNotCopyTheOtherPendingChanges()
        {
            const int Pairs = 32;
            const long Limit = Pairs * 8 * 1024L;

            foreach (var init in this.Inits)
            {
                init();
                var owners = C1.Create(this.Transaction, 10000);
                var target = C2.Create(this.Transaction);
                foreach (var owner in owners)
                {
                    owner.C1C2many2one = target;
                }

                // Leave the inverse unread so the loop measures tracking the pending changes.
                var changedOwner = owners[0];
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < Pairs; i++)
                {
                    changedOwner.RemoveC1C2many2one();
                    changedOwner.C1C2many2one = target;
                }

                Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, Limit);
            }
        }

        [Fact]
        public void ChangingOneObjectOfARoleDoesNotCopyTheRole()
        {
            const int Count = 4000;
            const long Limit = Count * 8 * 1024L;

            foreach (var init in this.Inits)
            {
                init();
                var c2s = C2.Create(this.Transaction, Count);

                // Commit the C2 objects so prefetch can load their inverse associations in one query.
                this.Transaction.Commit();
                var inverse = this.Transaction.Database.Context().M.C2.C1WhereC1C2one2many;
                var prefetch = new PrefetchPolicyBuilder().WithRule(inverse).Build();
                this.Transaction.Prefetch(prefetch, c2s);

                var c1 = C1.Create(this.Transaction);
                Assert.InRange(Allocated(Count, i => c1.AddC1C2many2many(c2s[i])), 0, Limit);
                Assert.InRange(Allocated(Count, i => c1.RemoveC1C2many2many(c2s[i])), 0, Limit);
                Assert.InRange(Allocated(Count, i => c1.AddC1C2one2many(c2s[i])), 0, Limit);
                Assert.InRange(Allocated(Count, i => c1.RemoveC1C2one2many(c2s[i])), 0, Limit);
            }
        }

        private static long Allocated(int count, Action<int> change)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < count; i++)
            {
                change(i);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
