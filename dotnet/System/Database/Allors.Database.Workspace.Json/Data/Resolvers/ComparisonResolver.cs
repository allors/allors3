// <copyright file="ComparisonResolver.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System;
    using System.Collections.Generic;
    using Data;
    using Meta;

    // An Equals or a Contains of a pull that names its object by id: an id that names no object counts as no object, so the
    // comparison answers no object, and its Not every object. An Equals without a property type compares the object itself:
    // every object of the extent is an instance of the extent's object type, so none answers the Not of that.
    internal sealed class ComparisonResolver : IResolver
    {
        private readonly IPropertyPredicate comparison;
        private readonly long objectId;
        private readonly Action<IPredicate> replace;
        private readonly IComposite objectType;

        internal ComparisonResolver(IPropertyPredicate comparison, long objectId, Action<IPredicate> replace, IComposite objectType)
        {
            this.comparison = comparison;
            this.objectId = objectId;
            this.replace = replace;
            this.objectType = objectType;
        }

        public void Prepare(HashSet<long> objectIds) => objectIds.Add(this.objectId);

        public void Resolve(Dictionary<long, IObject> objectById)
        {
            if (!objectById.TryGetValue(this.objectId, out var @object))
            {
                this.replace?.Invoke(this.comparison is Equals { PropertyType: null }
                    ? new Not(new Instanceof { ObjectType = this.objectType }) { Dependencies = this.comparison.Dependencies }
                    : new ContainedIn(this.comparison.PropertyType) { Objects = Array.Empty<IObject>(), Dependencies = this.comparison.Dependencies });
            }
            else if (this.comparison is Equals equals)
            {
                equals.Object = @object;
            }
            else
            {
                ((Contains)this.comparison).Object = @object;
            }
        }
    }
}
