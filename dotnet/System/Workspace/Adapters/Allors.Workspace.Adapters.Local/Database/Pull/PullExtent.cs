// <copyright file="LocalPullExtent.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the ISessionExtension type.</summary>

namespace Allors.Workspace.Adapters.Local
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Database;
    using Database.Data;
    using Database.Meta;
    using Database.Security;
    using Database.Services;
    using Extent = Database.Extent;

    public class PullExtent
    {
        private readonly IAccessControl acls;
        private readonly IPreparedExtents preparedExtents;
        private readonly IPreparedSelects preparedSelects;
        private readonly Database.Data.Pull pull;
        private readonly ITransaction transaction;

        public PullExtent(ITransaction transaction, Database.Data.Pull pull, IAccessControl acls,
            IPreparedSelects preparedSelects,
            IPreparedExtents preparedExtents)
        {
            this.transaction = transaction;
            this.pull = pull;
            this.acls = acls;
            this.preparedExtents = preparedExtents;
            this.preparedSelects = preparedSelects;
        }

        public void Execute(Pull response)
        {
            var extent = this.pull.Extent ?? (this.pull.ExtentRef.HasValue ? this.preparedExtents.Get(this.pull.ExtentRef.Value) : null);

            if (extent == null)
            {
                throw new Exception("Either an Extent or an ExtentRef is required.");
            }

            var prefetchPages = this.pull.Results?.All(v => v.Take.HasValue && v.Select == null && !v.SelectRef.HasValue) == true;

            // Prefetch result security when a mask, a select or the answer needs it.
            var resolved = extent.Resolve(this.pull.Arguments, this.acls, response.AllowedClasses, response.Include, response.PrefetchPolicyCache, this.transaction, prefetchResultSecurity: false);

            // A pull starts only from the objects that it includes, and pages them once it has left out the others.
            var objects = prefetchPages ? this.Pages(resolved, response) : Included(resolved.ToArray(), response).ToArray();

            if (this.pull.Results != null)
            {
                foreach (var result in this.pull.Results)
                {
                    try
                    {
                        var name = result.Name;

                        var select = result.Select;
                        if (select == null && result.SelectRef.HasValue)
                        {
                            select = this.preparedSelects.Get(result.SelectRef.Value);
                        }

                        if (select != null)
                        {
                            var include = select.Include ?? select.End.Include;

                            if (select.PropertyType != null)
                            {
                                select.PrefetchAssociations(objects, this.acls, response.Include, response.PrefetchPolicyCache, this.transaction);
                                if (select.PropertyType is IRoleType && objects.Length > 1)
                                {
                                    // A forward select checks permission on its sources even when its targets have no mask.
                                    response.PrefetchSecurity(objects);
                                }

                                objects = select.IsOne
                                    ? objects.Select(v => select.Get(v, this.acls, response.Include))
                                        .Where(v => v != null)
                                        .Cast<IObject>()
                                        .Distinct()
                                        .ToArray()
                                    : objects
                                        .SelectMany(v =>
                                        {
                                            var stepResult = select.Get(v, this.acls, response.Include);
                                            return stepResult is HashSet<object> set
                                                ? set.Cast<IObject>().ToArray()
                                                : ((Extent)stepResult)?.ToArray() ?? Array.Empty<IObject>();
                                        })
                                        .Distinct()
                                        .ToArray();

                                var propertyType = select.End.PropertyType;
                                name ??= propertyType.PluralFullName;
                            }

                            name ??= extent.ObjectType.PluralName;

                            if (result.Skip.HasValue || result.Take.HasValue)
                            {
                                // TODO: Total
                                var paged = result.Skip.HasValue ? objects.Skip(result.Skip.Value) : objects;
                                if (result.Take.HasValue)
                                {
                                    paged = paged.Take(result.Take.Value);
                                }

                                paged = paged.ToArray();

                                response.AddCollection(name, (IComposite)select.GetObjectType() ?? extent.ObjectType, paged, include);
                            }
                            else
                            {
                                response.AddCollection(name, (IComposite)select.GetObjectType() ?? extent.ObjectType, objects, include);
                            }
                        }
                        else
                        {
                            name ??= extent.ObjectType.PluralName;
                            var include = result.Include;

                            if (result.Skip.HasValue || result.Take.HasValue)
                            {
                                var paged = result.Skip.HasValue ? objects.Skip(result.Skip.Value) : objects;
                                if (result.Take.HasValue)
                                {
                                    paged = paged.Take(result.Take.Value);
                                }

                                response.AddCollection(name, extent.ObjectType, paged.ToArray(), include);
                            }
                            else
                            {
                                response.AddCollection(name, extent.ObjectType, objects, include);
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        throw new Exception($"Extent: {extent.ObjectType}, {result}", e);
                    }
                }
            }
            else
            {
                var name = extent.ObjectType.PluralName;
                response.AddCollection(name, objects);
            }
        }

        // The objects that the pages need: those that the pull includes, up to the end of the last page. Include reads the
        // security of an object whose class has a mask, so that security is prefetched for as many objects at a time as the
        // pages need.
        private IObject[] Pages(IEnumerable<IObject> resolved, Pull response)
        {
            var last = this.pull.Results.Where(v => v.Take > 0)
                .Select(v => (long)Math.Max(v.Skip ?? 0, 0) + v.Take.Value)
                .DefaultIfEmpty().Max();
            var required = (int)Math.Min(last, int.MaxValue);
            var objects = new List<IObject>();
            var chunk = new List<IObject>();
            using var candidates = resolved.GetEnumerator();
            while (objects.Count < required)
            {
                var remaining = required - objects.Count;
                // An array is already resolved. Reading ahead in a filtered extent would check more role permissions.
                var batchSize = resolved is IObject[] ? required : remaining;
                chunk.Clear();
                while (chunk.Count < batchSize && candidates.MoveNext())
                {
                    chunk.Add(candidates.Current);
                }

                objects.AddRange(Included(chunk, response).Take(remaining));
                if (chunk.Count < batchSize)
                {
                    break;
                }
            }

            return objects.ToArray();
        }

        private static IEnumerable<IObject> Included(IReadOnlyCollection<IObject> candidates, Pull response)
        {
            response.PrefetchSecurityForInclude(candidates);
            return candidates.Where(response.Include);
        }
    }
}
