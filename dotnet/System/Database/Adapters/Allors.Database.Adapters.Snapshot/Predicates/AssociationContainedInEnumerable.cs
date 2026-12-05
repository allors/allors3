// <copyright file="AssociationContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Snapshot
{
    using System.Collections.Generic;
    using Adapters;
    using Meta;

    internal sealed class AssociationContainedInEnumerable : Predicate
    {
        private readonly ExtentFiltered extent;
        private readonly IAssociationType associationType;
        private readonly IEnumerable<IObject> containingEnumerable;

        private HashSet<IObject> containing;
        private int evaluations;

        internal AssociationContainedInEnumerable(ExtentFiltered extent, IAssociationType associationType, IEnumerable<IObject> containingEnumerable)
        {
            extent.CheckForAssociationType(associationType);
            PredicateAssertions.AssertAssociationContainedIn(associationType, containingEnumerable);

            this.extent = extent;
            this.associationType = associationType;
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

            if (this.associationType.IsMany)
            {
                foreach (var assoc in strategy.GetCompositesAssociation<IObject>(this.associationType))
                {
                    if (this.containing.Contains(assoc))
                    {
                        return ThreeValuedLogic.True;
                    }
                }

                return ThreeValuedLogic.False;
            }

            var association = strategy.GetCompositeAssociation(this.associationType);
            if (association != null)
            {
                return this.containing.Contains(association)
                           ? ThreeValuedLogic.True
                           : ThreeValuedLogic.False;
            }

            return ThreeValuedLogic.False;
        }
    }
}
