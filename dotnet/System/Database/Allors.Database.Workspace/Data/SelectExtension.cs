// <copyright file="TreeNode.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Data
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using Domain;
    using Meta;
    using Security;

    public static class SelectExtension
    {
        private static bool Match(this Select @this, object value, IAccessControl acls, Func<IObject, bool> include)
        {
            if (value is IObject obj)
            {
                // A select stops at an object that the pull does not include.
                if (!include(obj))
                {
                    return false;
                }

                if (@this.OfType != null && !@this.OfType.IsAssignableFrom(obj.Strategy.Class))
                {
                    return false;
                }

                // The associated object holds the role of the relation, so its access control list decides.
                if (@this.PropertyType is IAssociationType associationType && !acls[obj].CanRead(associationType.RoleType))
                {
                    return false;
                }
            }

            return true;
        }

        public static void PrefetchAssociations(this Select @this, IObject[] objects, IAccessControl acls, Func<IObject, bool> include, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction)
        {
            // An association checks permission on its targets. A forward role needs their security when a mask applies, or
            // when a later step checks permission on them.
            Select last = null;
            Select lastToMany = null;
            for (var step = @this; step?.PropertyType?.ObjectType is IComposite type; step = step.Next)
            {
                if (step.PropertyType is IAssociationType || step.ExistNext || type.Classes.Any(acls.HasMask))
                {
                    last = step;
                    if (step.PropertyType.IsMany)
                    {
                        lastToMany = step;
                    }
                }
            }

            for (var step = @this; last != null && objects.Length > 0; step = step.Next)
            {
                // From a single object, a chain of to-one steps has nothing to batch.
                if (objects.Length == 1 && lastToMany == null)
                {
                    return;
                }

                if (step.PropertyType is IRoleType roleType)
                {
                    if (objects.Length > 1)
                    {
                        transaction.Prefetch(prefetchPolicyCache.Security, objects);
                    }

                    objects = objects.Where(v => acls[v].CanRead(roleType)).ToArray();
                }

                // Prefetch the relation and its targets' security together. A single to-one lookup is cheaper directly.
                if (objects.Length > 1 || (objects.Length == 1 && step.PropertyType.IsMany))
                {
                    var policy = prefetchPolicyCache.ForNodes(new[] { new Node(step.PropertyType) });
                    transaction.Prefetch(policy, objects);
                }

                if (step == last)
                {
                    return;
                }

                // Only the objects reached by this step can supply the next step.
                var reached = new HashSet<IObject>();
                foreach (var source in objects)
                {
                    switch (step.Get(source, acls, include, followNext: false))
                    {
                        case IObject target:
                            reached.Add(target);
                            break;
                        case IEnumerable<IObject> targets:
                            reached.UnionWith(targets);
                            break;
                    }
                }

                objects = reached.ToArray();
                if (step == lastToMany)
                {
                    lastToMany = null;
                }
            }
        }

        /// <summary>
        /// Follows the select from the object, through the objects that <paramref name="include"/> accepts and along the roles
        /// that the user may read. The caller decides whether the select may start from the object.
        /// </summary>
        public static object Get(this Select @this, IObject @object, IAccessControl acls, Func<IObject, bool> include) => @this.Get(@object, acls, include, followNext: true);

        private static object Get(this Select @this, IObject @object, IAccessControl acls, Func<IObject, bool> include, bool followNext)
        {
            var acl = acls[@object];
            if (@this.PropertyType is IAssociationType || acl.CanRead((IRoleType)@this.PropertyType))
            {
                if (followNext && @this.ExistNext)
                {
                    var current = @this.PropertyType.Get(@object.Strategy);

                    switch (current)
                    {
                        case null:
                            return null;
                        case IObject currentObject:
                            return @this.Match(currentObject, acls, include) ? @this.Next.Get(currentObject, acls, include) : null;
                        default:
                            var results = new HashSet<object>();
                            foreach (var item in (IEnumerable)current)
                            {
                                if (!@this.Match(item, acls, include))
                                {
                                    continue;
                                }

                                var nextValueResult = @this.Next.Get((IObject)item, acls, include);
                                if (nextValueResult is HashSet<object> set)
                                {
                                    results.UnionWith(set);
                                }
                                else if (nextValueResult != null)
                                {
                                    results.Add(nextValueResult);
                                }
                            }

                            return results;
                    }
                }

                var selection = @this.PropertyType.Get(@object.Strategy);
                return selection switch
                {
                    null => null,
                    IObject currentObject => @this.Match(currentObject, acls, include) ? currentObject : null,
                    IEnumerable<IObject> enumerable => enumerable.Where(v => @this.Match(v, acls, include)).ToArray(),
                    var unit => unit,
                };
            }

            return null;
        }

        public static bool Set(this Select @this, IObject @object, IAccessControl acls, object value)
        {
            var acl = acls[@object];
            if (@this.ExistNext)
            {
                // TODO: Access check for AssociationType
                if (@this.PropertyType is IAssociationType || acl.CanRead((IRoleType)@this.PropertyType))
                {
                    if (@this.PropertyType.Get(@object.Strategy) is IObject property)
                    {
                        @this.Next.Set(property, acls, value);
                        return true;
                    }
                }

                return false;
            }

            if (@this.PropertyType is IRoleType roleType && acl.CanWrite(roleType))
            {
                roleType.Set(@object.Strategy, value);
                return true;
            }

            return false;
        }

        public static void Ensure(this Select @this, IObject @object, IAccessControl acls)
        {
            var acl = acls[@object];

            if (@this.PropertyType is IRoleType roleType)
            {
                if (roleType.IsMany)
                {
                    throw new NotSupportedException("RoleType with multiplicity many");
                }

                if (roleType.ObjectType.IsComposite && acl.CanRead(roleType))
                {
                    var role = roleType.Get(@object.Strategy);
                    if (role == null && acl.CanWrite(roleType))
                    {
                        role = @object.Strategy.Transaction.Create((IClass)roleType.ObjectType);
                        roleType.Set(@object.Strategy, role);
                    }

                    if (@this.ExistNext && role is IObject next)
                    {
                        @this.Next.Ensure(next, acls);
                    }
                }
            }
            else
            {
                var associationType = (IAssociationType)@this.PropertyType;
                if (associationType.IsMany)
                {
                    throw new NotSupportedException("AssociationType with multiplicity many");
                }

                // TODO: Access check for AssociationType
                if (associationType.Get(@object.Strategy) is IObject association && @this.ExistNext)
                {
                    @this.Next.Ensure(association, acls);
                }
            }
        }
    }
}
