// <copyright file="RoleLike.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using Adapters;
    using Meta;

    internal sealed class RoleLike : Predicate
    {
        private readonly IRoleType roleType;
        private readonly RoleLikePattern pattern;

        internal RoleLike(ExtentFiltered extent, IRoleType roleType, string like)
        {
            extent.CheckForRoleType(roleType);
            PredicateAssertions.ValidateRoleLikeFilter(roleType, like);

            this.roleType = roleType;
            this.pattern = new RoleLikePattern(like);
        }

        internal override ThreeValuedLogic Evaluate(Strategy strategy)
        {
            var value = (string)strategy.GetInternalizedUnitRole(this.roleType);

            if (value == null)
            {
                return ThreeValuedLogic.Unknown;
            }

            return this.pattern.IsMatch(value)
                       ? ThreeValuedLogic.True
                       : ThreeValuedLogic.False;
        }
    }
}
