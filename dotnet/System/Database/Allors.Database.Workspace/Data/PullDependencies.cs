// <copyright file="PullDependencies.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Data
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using Domain;
    using Meta;
    using Security;

    public static class PullDependencies
    {
        /// <summary>
        /// Adds to the objects of a pull the objects along their dependencies, and along the dependencies of the objects that it adds.
        /// A role is followed when the user may read it on the object that holds it.
        /// </summary>
        public static void Resolve(this IDictionary<IClass, ISet<IPropertyType>> dependencies, ISet<IObject> objects, IAccessControl acls, Func<IObject, bool> include, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction, CancellationToken cancellationToken = default)
        {
            if (dependencies == null)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var current = objects.ToArray();

            while (current.Length > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var added = new List<IObject>();

                void Add(IObject @object)
                {
                    if (include(@object) && objects.Add(@object))
                    {
                        added.Add(@object);
                    }
                }

                foreach (var grouping in current.GroupBy(v => v.Strategy.Class, v => v))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var @class = grouping.Key;
                    var grouped = grouping.ToArray();

                    if (dependencies.TryGetValue(@class, out var propertyTypes))
                    {
                        var prefetchPolicy = prefetchPolicyCache.ForDependency(@class, propertyTypes);
                        transaction.Prefetch(prefetchPolicy, grouped);

                        foreach (var @object in grouped)
                        {
                            foreach (var propertyType in propertyTypes)
                            {
                                if (propertyType is IRoleType roleType)
                                {
                                    if (!acls[@object].CanRead(roleType))
                                    {
                                        continue;
                                    }

                                    if (roleType.IsOne)
                                    {
                                        Add(@object.Strategy.GetCompositeRole(roleType));
                                    }
                                    else
                                    {
                                        foreach (var role in @object.Strategy.GetCompositesRole<IObject>(roleType))
                                        {
                                            Add(role);
                                        }
                                    }
                                }
                                else
                                {
                                    // The associated object holds the role of the relation, so its access control list decides.
                                    var associationType = (IAssociationType)propertyType;
                                    if (associationType.IsOne)
                                    {
                                        var association = @object.Strategy.GetCompositeAssociation(associationType);
                                        if (association != null && acls[association].CanRead(associationType.RoleType))
                                        {
                                            Add(association);
                                        }
                                    }
                                    else
                                    {
                                        foreach (var association in @object.Strategy.GetCompositesAssociation<IObject>(associationType))
                                        {
                                            if (acls[association].CanRead(associationType.RoleType))
                                            {
                                                Add(association);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                current = added.ToArray();
            }
        }
    }
}
