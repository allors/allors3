// <copyright file="RoleOneContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System.Collections.Generic;
    using Adapters;
    using Meta;

    internal sealed class RoleOneContainedInEnumerable : Predicate
    {
        private readonly ExtentFiltered extent;
        private readonly IRoleType roleType;
        private readonly IEnumerable<IObject> containingEnumerable;

        private HashSet<IObject> containing;
        private int evaluations;

        internal RoleOneContainedInEnumerable(ExtentFiltered extent, IRoleType roleType, IEnumerable<IObject> containingEnumerable)
        {
            extent.CheckForRoleType(roleType);
            PredicateAssertions.ValidateRoleContainedIn(roleType, containingEnumerable);

            this.extent = extent;
            this.roleType = roleType;
            this.containingEnumerable = containingEnumerable;
        }

        internal override ThreeValuedLogic Evaluate(Strategy strategy)
        {
            // The list is read once for each evaluation of the extent, not once for each object.
            if (this.evaluations != this.extent.Evaluations)
            {
                this.containing = new HashSet<IObject>(this.containingEnumerable);
                this.evaluations = this.extent.Evaluations;
            }

            var roleStrategy = strategy.GetCompositeRole(this.roleType);

            if (roleStrategy == null)
            {
                return ThreeValuedLogic.False;
            }

            return this.containing.Contains(roleStrategy)
                       ? ThreeValuedLogic.True
                       : ThreeValuedLogic.False;
        }
    }
}
