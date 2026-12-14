// <copyright file="ExtentAccess.cs" company="Allors bv">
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

    public static class ExtentAccess
    {
        /// <summary>
        /// Answers the extent of a pull with the objects on which the user may read every role that its conditions, their
        /// paths and its sorts use. Union, intersect and except count the roles of every operand.
        /// A nested extent counts only the objects that <paramref name="include"/> accepts and on which the user may read
        /// the roles that it uses. A predicate along an association counts only the objects on the other side that
        /// <paramref name="include"/> accepts and on which the user may read the role.
        /// A predicate on a role counts an object that <paramref name="include"/> does not accept, and an id that names no
        /// object, as no object. A role can hold such an object only when a class of its type is not among
        /// <paramref name="allowedClasses"/>, or a mask can hide an object of the class. So does an Equals without a
        /// property type, which compares the object itself.
        /// The answer itself is not filtered with <paramref name="include"/>: that is left to the caller.
        /// A caller that prefetches its own result pages can set <paramref name="prefetchResultSecurity"/> to false.
        /// The resolver still prefetches the security it needs for its own access checks.
        /// </summary>
        public static IEnumerable<IObject> Resolve(this IExtent extent, IArguments arguments, IAccessControl acls, ISet<IClass> allowedClasses, Func<IObject, bool> include, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction, bool prefetchResultSecurity = true) =>
            new Resolver(arguments, acls, allowedClasses, include, prefetchPolicyCache, transaction).Resolve(extent, prefetchResultSecurity);

        // Builds a copy of the extent in which nested extents and predicates along an association are answered, and never
        // changes the extent itself: prepared extents are shared.
        private sealed class Resolver : IVisitor
        {
            private readonly IArguments arguments;
            private readonly IAccessControl acls;
            private readonly ISet<IClass> allowedClasses;
            private readonly Func<IObject, bool> include;
            private readonly IPrefetchPolicyCache prefetchPolicyCache;
            private readonly ITransaction transaction;

            // The roles that the extent being copied uses.
            private HashSet<IRoleType> roleTypes;

            // The object type of the extent whose predicate is being copied.
            private IComposite objectType;

            // The objects that meet the conditions of the extent whose predicate is being copied, as an extent, or null.
            private IExtent candidates;

            // The copy that the last visit made.
            private object copy;

            public Resolver(IArguments arguments, IAccessControl acls, ISet<IClass> allowedClasses, Func<IObject, bool> include, IPrefetchPolicyCache prefetchPolicyCache, ITransaction transaction)
            {
                this.arguments = arguments;
                this.acls = acls;
                this.allowedClasses = allowedClasses;
                this.include = include;
                this.prefetchPolicyCache = prefetchPolicyCache;
                this.transaction = transaction;
            }

            public IEnumerable<IObject> Resolve(IExtent extent, bool prefetchResultSecurity = true)
            {
                var outer = this.roleTypes;
                this.roleTypes = new HashSet<IRoleType>();

                try
                {
                    var copy = this.Copy(extent);
                    var roleTypes = this.roleTypes.ToArray();

                    var objects = copy.Build(this.transaction, this.arguments).ToArray();
                    if (prefetchResultSecurity || roleTypes.Length != 0)
                    {
                        this.transaction.Prefetch(this.prefetchPolicyCache.Security, objects);
                    }

                    return roleTypes.Length == 0 ? objects : objects.Where(v => roleTypes.All(this.acls[v].CanRead));
                }
                finally
                {
                    this.roleTypes = outer;
                }
            }

            public void VisitExtent(Extent visited)
            {
                this.AddSorts(visited.Sorting);

                var outerObjectType = this.objectType;
                var outerCandidates = this.candidates;
                this.objectType = visited.ObjectType;
                this.candidates = null;
                var predicate = visited.Predicate is And conjunction ? this.CopyConditions(conjunction) : this.CopyUnlessShaken(visited.Predicate);
                this.objectType = outerObjectType;
                this.candidates = outerCandidates;

                this.copy = new Extent(visited.ObjectType) { Predicate = predicate, Sorting = visited.Sorting };
            }

            public void VisitUnion(Union visited)
            {
                this.AddSorts(visited.Sorting);
                this.copy = new Union(this.Copy(visited.Operands)) { Sorting = visited.Sorting };
            }

            public void VisitIntersect(Intersect visited)
            {
                this.AddSorts(visited.Sorting);
                this.copy = new Intersect(this.Copy(visited.Operands)) { Sorting = visited.Sorting };
            }

            public void VisitExcept(Except visited)
            {
                this.AddSorts(visited.Sorting);
                this.copy = new Except(this.Copy(visited.Operands)) { Sorting = visited.Sorting };
            }

            public void VisitAnd(And visited) => this.copy = new And(this.Copy(visited.Operands)) { Dependencies = visited.Dependencies };

            public void VisitOr(Or visited) => this.copy = new Or(this.Copy(visited.Operands)) { Dependencies = visited.Dependencies };

            public void VisitNot(Not visited) => this.copy = new Not(this.CopyUnlessShaken(visited.Operand)) { Dependencies = visited.Dependencies };

            public void VisitBetween(Between visited)
            {
                var paths = visited.Paths?.ToArray();
                var values = paths?.Length == 2 ? paths : visited.Parameter != null
                    ? this.arguments.ResolveUnits(visited.RoleType.ObjectType.Tag, visited.Parameter)
                    : visited.Values?.ToArray();
                this.AddRoleTypes(visited.RoleType);
                if (values?.Length >= 2)
                {
                    this.AddRoleTypes(values[0] as IRoleType, values[1] as IRoleType);
                }

                this.copy = new Between(visited.RoleType) { Values = values, Dependencies = visited.Dependencies };
            }

            public void VisitGreaterThan(GreaterThan visited)
            {
                var value = this.ComparisonValue(visited.RoleType, visited.Path, visited.Parameter, visited.Value);
                this.AddRoleTypes(visited.RoleType, value as IRoleType);
                this.copy = new GreaterThan(visited.RoleType) { Value = value, Dependencies = visited.Dependencies };
            }

            public void VisitLessThan(LessThan visited)
            {
                var value = this.ComparisonValue(visited.RoleType, visited.Path, visited.Parameter, visited.Value);
                this.AddRoleTypes(visited.RoleType, value as IRoleType);
                this.copy = new LessThan(visited.RoleType) { Value = value, Dependencies = visited.Dependencies };
            }

            public void VisitLike(Like visited)
            {
                this.AddRoleTypes(visited.RoleType);
                this.copy = visited;
            }

            public void VisitEquals(Equals visited)
            {
                this.copy = visited;

                // An Equals without a value takes no part in the extent.
                switch (visited.PropertyType)
                {
                    case IRoleType roleType when roleType.ObjectType.IsUnit:
                        var value = this.ComparisonValue(roleType, visited.Path, visited.Parameter, visited.Value);
                        if (value != null)
                        {
                            this.AddRoleTypes(roleType, value as IRoleType);
                        }

                        this.copy = new Equals(roleType) { Value = value, Dependencies = visited.Dependencies };
                        break;

                    case IRoleType roleType:
                        if (roleType.IsMany)
                        {
                            throw new ArgumentException("Equals requires a role that holds one object. Use Contains for a role that holds several objects.");
                        }

                        if (this.Names(visited.Parameter, visited.Object, out var seen))
                        {
                            this.AddRoleTypes(roleType);
                            if (seen == null)
                            {
                                this.copy = None(roleType, visited.Dependencies);
                            }
                        }

                        break;

                    case IAssociationType associationType:
                        this.copy = this.Along(associationType, visited, visited.Parameter, visited.Object);
                        break;

                    // A prepared extent can hold an object from an earlier transaction.
                    case null:
                        var id = visited.Parameter != null ? this.arguments.ResolveObject(visited.Parameter) : visited.Object?.Id;
                        if (id.HasValue)
                        {
                            var current = this.transaction.Instantiate(id.Value);
                            this.copy = current != null && this.include(current)
                                ? new Equals { Object = current, Dependencies = visited.Dependencies }
                                : NoObject(this.objectType, visited.Dependencies);
                        }

                        break;
                }
            }

            public void VisitContains(Contains visited)
            {
                this.copy = visited;

                switch (visited.PropertyType)
                {
                    case IRoleType roleType:
                        if (roleType.IsOne)
                        {
                            throw new ArgumentException("Contains requires a role that holds several objects. Use Equals for a role that holds one object.");
                        }

                        this.AddRoleTypes(roleType);
                        if (this.Names(visited.Parameter, visited.Object, out var seen) && seen == null)
                        {
                            this.copy = None(roleType, visited.Dependencies);
                        }

                        break;

                    case IAssociationType associationType:
                        this.copy = this.Along(associationType, visited, visited.Parameter, visited.Object);
                        break;
                }
            }

            public void VisitExists(Exists visited)
            {
                if (visited.Parameter != null)
                {
                    throw new NotSupportedException("A pull does not support an Exists predicate with a parameter: the access check needs the role that an extent uses before the extent runs. Name the role or association in the predicate instead.");
                }

                this.copy = visited;

                switch (visited.PropertyType)
                {
                    case IRoleType roleType:
                        this.AddRoleTypes(roleType);
                        if (this.CanHoldHidden(roleType))
                        {
                            this.copy = new ContainedIn(roleType) { Objects = this.Held(roleType), Dependencies = visited.Dependencies };
                        }

                        break;

                    case IAssociationType associationType:
                        this.copy = new ContainedIn(associationType) { Objects = this.Holders(associationType), Dependencies = visited.Dependencies };
                        break;
                }
            }

            public void VisitInstanceOf(Instanceof visited)
            {
                this.copy = visited;

                switch (visited.PropertyType)
                {
                    case IRoleType roleType:
                        this.AddRoleTypes(roleType);
                        if (this.CanHoldHidden(roleType))
                        {
                            this.copy = new And(visited, new ContainedIn(roleType) { Objects = this.Held(roleType) }) { Dependencies = visited.Dependencies };
                        }

                        break;

                    // The predicate itself still decides on the type, and fails as before on an association with
                    // multiplicity many.
                    case IAssociationType associationType:
                        this.copy = new And(visited, new ContainedIn(associationType) { Objects = this.Holders(associationType) }) { Dependencies = visited.Dependencies };
                        break;
                }
            }

            public void VisitContainedIn(ContainedIn visited)
            {
                // A prepared extent can hold objects from an earlier transaction.
                var objects = visited.Parameter != null ? this.Objects(visited.Parameter) : visited.Objects != null ? this.transaction.Instantiate(visited.Objects) : null;

                this.copy = visited;

                switch (visited.PropertyType)
                {
                    case IRoleType roleType:
                        this.AddRoleTypes(roleType);
                        if (objects == null)
                        {
                            this.copy = new ContainedIn(roleType) { Objects = this.Answer(visited.Extent), Dependencies = visited.Dependencies };
                        }
                        else if (this.CanHoldHidden(roleType))
                        {
                            this.copy = new ContainedIn(roleType) { Objects = this.Included(objects), Dependencies = visited.Dependencies };
                        }

                        break;

                    case IAssociationType associationType:
                        var others = objects != null ? this.Readable(objects, associationType.RoleType) : this.Answer(visited.Extent, associationType.RoleType);
                        this.copy = new ContainedIn(associationType) { Objects = others, Dependencies = visited.Dependencies };
                        break;
                }
            }

            public void VisitSort(Sort visited) => this.AddRoleTypes(visited.RoleType);

            public void VisitSelect(Select visited) => throw new InvalidOperationException("An extent holds no select.");

            public void VisitNode(Node visited) => throw new InvalidOperationException("An extent holds no node.");

            public void VisitPull(Pull visited) => throw new InvalidOperationException("An extent holds no pull.");

            public void VisitResult(Result visited) => throw new InvalidOperationException("An extent holds no result.");

            public void VisitProcedure(Procedure procedure) => throw new InvalidOperationException("An extent holds no procedure.");

            private IExtent Copy(IExtent extent)
            {
                extent.Accept(this);
                return (IExtent)this.copy;
            }

            private IExtent[] Copy(IExtent[] operands) => operands?.Select(v => this.Copy(v)).ToArray();

            private IPredicate[] Copy(IPredicate[] operands) => operands?.Select(this.CopyUnlessShaken).ToArray();

            // A predicate that tree shaking leaves out takes no part in the extent, so the roles that it uses do not count.
            private IPredicate CopyUnlessShaken(IPredicate predicate)
            {
                if (predicate == null || predicate.ShouldTreeShake(this.arguments))
                {
                    return predicate;
                }

                predicate.Accept(this);
                return (IPredicate)this.copy;
            }

            // Every object of the extent meets each operand of its And. The operands that load no objects on the other side of
            // a relation are copied first, and the objects that meet them are the candidates: the other operands load only the
            // objects on the other side of a candidate.
            private IPredicate CopyConditions(And visited)
            {
                if (((IPredicate)visited).ShouldTreeShake(this.arguments))
                {
                    return visited;
                }

                var operands = visited.Operands;
                var loading = operands.Select(this.LoadsRelations).ToArray();
                if (!loading.Contains(true))
                {
                    return this.CopyUnlessShaken(visited);
                }

                var copies = new IPredicate[operands.Length];
                var conditions = new List<IPredicate>();
                for (var i = 0; i < operands.Length; i++)
                {
                    if (!loading[i])
                    {
                        copies[i] = this.CopyUnlessShaken(operands[i]);
                        if (operands[i]?.ShouldTreeShake(this.arguments) == false)
                        {
                            conditions.Add(copies[i]);
                        }
                    }
                }

                this.candidates = conditions.Count != 0 ? new Extent(this.objectType) { Predicate = new And(conditions.ToArray()) } : null;

                for (var i = 0; i < operands.Length; i++)
                {
                    if (loading[i])
                    {
                        copies[i] = this.CopyUnlessShaken(operands[i]);
                    }
                }

                return new And(copies) { Dependencies = visited.Dependencies };
            }

            // Whether copying the predicate loads the objects on the other side of a relation: an Exists or an Instanceof
            // along an association, or along a role that can hold an object that the pull does not include.
            private bool LoadsRelations(IPredicate predicate) => predicate switch
            {
                null => false,
                _ when predicate.ShouldTreeShake(this.arguments) => false,
                Exists { Parameter: null, PropertyType: IAssociationType } => true,
                Exists { Parameter: null, PropertyType: IRoleType roleType } => this.CanHoldHidden(roleType),
                Instanceof { PropertyType: IAssociationType } => true,
                Instanceof { PropertyType: IRoleType roleType } => this.CanHoldHidden(roleType),
                And conjunction => conjunction.Operands?.Any(this.LoadsRelations) == true,
                Or disjunction => disjunction.Operands?.Any(this.LoadsRelations) == true,
                Not negation => this.LoadsRelations(negation.Operand),
                _ => false,
            };

            private object ComparisonValue(IRoleType roleType, IRoleType path, string parameter, object value) =>
                path ?? (parameter == null ? value : this.arguments.ResolveUnit(roleType.ObjectType.Tag, parameter));

            private IPredicate Along(IAssociationType associationType, IPredicate visited, string parameter, IObject other)
            {
                if (visited is Equals && !associationType.IsOne)
                {
                    throw new ArgumentException("Equals requires an association that holds one object. Use Contains for an association that holds several objects.");
                }

                if (visited is Contains && !associationType.IsMany)
                {
                    throw new ArgumentException("Contains requires an association that holds several objects. Use Equals for an association that holds one object.");
                }

                if (parameter == null && other == null)
                {
                    return visited;
                }

                other = this.Object(parameter, other);
                if (other != null && this.include(other) && this.acls[other].CanRead(associationType.RoleType))
                {
                    return visited is Equals
                        ? new Equals(associationType) { Object = other, Dependencies = visited.Dependencies }
                        : new Contains(associationType) { Object = other, Dependencies = visited.Dependencies };
                }

                return new ContainedIn(associationType) { Objects = Array.Empty<IObject>(), Dependencies = visited.Dependencies };
            }

            // A predicate that no object answers, and whose Not every object answers.
            private static ContainedIn None(IPropertyType propertyType, string[] dependencies) =>
                new ContainedIn(propertyType) { Objects = Array.Empty<IObject>(), Dependencies = dependencies };

            // A predicate that no object of the object type answers, and whose Not every object of it answers: every object
            // of an extent is an instance of the extent's object type.
            private static Not NoObject(IComposite objectType, string[] dependencies) =>
                new Not(new Instanceof { ObjectType = objectType }) { Dependencies = dependencies };

            // Whether a comparison names an object, by its parameter or itself. The object that it names is seen when the pull
            // includes it; an id that names no object, or an object that the pull does not include, leaves none seen.
            private bool Names(string parameter, IObject @object, out IObject seen)
            {
                var named = parameter == null ? @object != null : this.arguments.ResolveObject(parameter).HasValue;
                @object = named ? this.Object(parameter, @object) : null;
                seen = @object != null && this.include(@object) ? @object : null;
                return named;
            }

            // Whether the role can hold an object that the pull does not include: a class of its type is outside the
            // workspace, or a mask can hide an object of the class.
            private bool CanHoldHidden(IRoleType roleType) =>
                roleType.ObjectType is IComposite composite && composite.Classes.Any(v => this.allowedClasses?.Contains(v) != true || this.acls.HasMask(v));

            // The objects that the role holds, and that the pull includes: with candidates, those that a candidate holds.
            private IObject[] Held(IRoleType roleType)
            {
                var extent = this.transaction.Extent((IComposite)roleType.ObjectType);
                if (this.candidates != null)
                {
                    extent.Filter.AddContainedIn(roleType.AssociationType, this.candidates.Build(this.transaction, this.arguments));
                }
                else
                {
                    extent.Filter.AddExists(roleType.AssociationType);
                }

                return this.Included(extent.ToArray());
            }

            private IObject[] Included(IEnumerable<IObject> objects)
            {
                var array = objects as IObject[] ?? objects.ToArray();
                this.transaction.Prefetch(this.prefetchPolicyCache.Security, array);
                return array.Where(this.include).ToArray();
            }

            // The objects that hold the role of the association, that the pull includes, and on which the user may read the role:
            // with candidates, those whose role holds a candidate.
            private IObject[] Holders(IAssociationType associationType)
            {
                var extent = this.transaction.Extent(associationType.ObjectType);
                if (this.candidates != null)
                {
                    extent.Filter.AddContainedIn(associationType.RoleType, this.candidates.Build(this.transaction, this.arguments));
                }
                else
                {
                    extent.Filter.AddExists(associationType.RoleType);
                }

                return this.Readable(extent.ToArray(), associationType.RoleType);
            }

            private IObject[] Readable(IEnumerable<IObject> objects, IRoleType roleType)
            {
                var array = objects as IObject[] ?? objects.ToArray();
                this.transaction.Prefetch(this.prefetchPolicyCache.Security, array);
                return array.Where(v => this.include(v) && this.acls[v].CanRead(roleType)).ToArray();
            }

            // The objects of a nested extent that the pull includes, and on which the user may read the role, when one is given.
            private IObject[] Answer(IExtent extent, IRoleType roleType = null) =>
                this.Resolve(extent).Where(v => this.include(v) && (roleType == null || this.acls[v].CanRead(roleType))).ToArray();

            // A prepared extent can hold an object from an earlier transaction.
            private IObject Object(string parameter, IObject @object)
            {
                if (parameter == null)
                {
                    return @object != null ? this.transaction.Instantiate(@object.Id) : null;
                }

                var id = this.arguments.ResolveObject(parameter);
                return id.HasValue ? this.transaction.Instantiate(id.Value) : null;
            }

            private IObject[] Objects(string parameter) =>
                this.arguments.ResolveObjects(parameter)?.Select(v => this.transaction.Instantiate(v)).Where(v => v != null).ToArray() ?? Array.Empty<IObject>();

            private void AddSorts(Sort[] sorting)
            {
                if (sorting != null)
                {
                    foreach (var sort in sorting)
                    {
                        sort.Accept(this);
                    }
                }
            }

            private void AddRoleTypes(params IRoleType[] roleTypes)
            {
                foreach (var roleType in roleTypes)
                {
                    if (roleType != null)
                    {
                        this.roleTypes.Add(roleType);
                    }
                }
            }
        }
    }
}
