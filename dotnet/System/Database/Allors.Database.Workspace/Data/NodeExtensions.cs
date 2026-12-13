// <copyright file="TreeNode.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Data
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Domain;
    using Meta;
    using Security;

    // An include hands each object that it reaches to add, and goes on only from the objects that include accepts.
    public static class NodeExtensions
    {
        public static void Resolve(this Node[] treeNodes, ICollection<IObject> collection, IAccessControl acls, Func<IObject, bool> include, Action<IObject> add, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction)
        {
            if (treeNodes.Length == 0 || collection == null || collection.Count == 0)
            {
                return;
            }

            var prefetchPolicy = prefetchPolicyCache.ForNodes(treeNodes);
            transaction.Prefetch(prefetchPolicy, collection);

            foreach (var node in treeNodes)
            {
                foreach (var @object in collection)
                {
                    node.Resolve(@object, acls, include, add, prefetchPolicyCache, transaction);
                }
            }
        }

        public static void Resolve(this Node[] treeNodes, IObject @object, IAccessControl acls, Func<IObject, bool> include, Action<IObject> add, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction)
        {
            if (treeNodes.Length == 0 || @object == null)
            {
                return;
            }

            var prefetchPolicy = prefetchPolicyCache.ForNodes(treeNodes);
            transaction.Prefetch(prefetchPolicy, new[] { @object });

            foreach (var node in treeNodes)
            {
                node.Resolve(@object, acls, include, add, prefetchPolicyCache, transaction);
            }
        }

        private static void Resolve(this Node @this, IObject @object, IAccessControl acls, Func<IObject, bool> include, Action<IObject> add, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction)
        {
            if (@object == null)
            {
                return;
            }

            var acl = acls[@object];
            if (!(@this.PropertyType is IAssociationType) && !acl.CanRead((IRoleType)@this.PropertyType))
            {
                return;
            }

            if (@this.PropertyType is IRoleType roleType)
            {
                if (roleType.ObjectType.IsComposite)
                {
                    if (roleType.IsOne)
                    {
                        var compositeRole = @object.Strategy.GetCompositeRole(roleType);
                        if (compositeRole != null && include(compositeRole))
                        {
                            add(compositeRole);

                            @this.Nodes.Resolve(compositeRole, acls, include, add, prefetchPolicyCache, transaction);
                        }
                    }
                    else
                    {
                        var compositesRole = @object.Strategy.GetCompositesRole<IObject>(roleType).Where(include).ToArray();
                        foreach (var role in compositesRole)
                        {
                            add(role);
                        }

                        @this.Nodes.Resolve(compositesRole, acls, include, add, prefetchPolicyCache, transaction);
                    }
                }
            }
            else if (@this.PropertyType is IAssociationType associationType)
            {
                // The associated object holds the role of the relation, so its access control list decides.
                if (associationType.IsOne)
                {
                    var compositeAssociation = @object.Strategy.GetCompositeAssociation(associationType);
                    if (compositeAssociation != null && include(compositeAssociation) && acls[compositeAssociation].CanRead(associationType.RoleType))
                    {
                        add(compositeAssociation);

                        @this.Nodes.Resolve(compositeAssociation, acls, include, add, prefetchPolicyCache, transaction);
                    }
                }
                else
                {
                    var compositesAssociation = @object.Strategy.GetCompositesAssociation<IObject>(associationType)
                        .Where(v => include(v) && acls[v].CanRead(associationType.RoleType))
                        .ToArray();
                    foreach (var association in compositesAssociation)
                    {
                        add(association);
                    }

                    @this.Nodes.Resolve(compositesAssociation, acls, include, add, prefetchPolicyCache, transaction);
                }
            }
        }
    }
}
