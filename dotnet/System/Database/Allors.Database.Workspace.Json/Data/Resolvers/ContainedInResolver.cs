// <copyright file="FromJson.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System.Collections.Generic;
    using System.Linq;
    using Data;

    public class ContainedInResolver : IResolver
    {
        private readonly ContainedIn containedIn;
        private readonly long[] objectIds;

        public ContainedInResolver(ContainedIn containedIn, long[] objectIds)
        {
            this.containedIn = containedIn;
            this.objectIds = objectIds;
        }

        public void Prepare(HashSet<long> objectIds) => objectIds.UnionWith(this.objectIds);

        // An id that names no object names nothing that a role or an association can hold.
        public void Resolve(Dictionary<long, IObject> objectById) => this.containedIn.Objects = this.objectIds.Where(objectById.ContainsKey).Select(v => objectById[v]).ToArray();
    }
}
