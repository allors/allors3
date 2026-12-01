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
    }
}
