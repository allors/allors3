// <copyright file="FromJson.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System.Collections.Generic;
    using System.Linq;
    using Allors.Protocol.Json;
    using Data;
    using Meta;

    public class FromJson
    {
        private readonly ITransaction transaction;
        private readonly IList<IResolver> resolvers;

        public IMetaPopulation MetaPopulation { get; }

        public IUnitConvert UnitConvert { get; }

        /// <summary>
        /// The classes of the workspace: an object type that a pull names must have one of them. Null when the request may
        /// name any object type.
        /// </summary>
        public ISet<IClass> AllowedClasses { get; }

        public FromJson(ITransaction transaction, IUnitConvert unitConvert)
        {
            this.transaction = transaction;
            this.MetaPopulation = this.transaction.Database.MetaPopulation;
            this.UnitConvert = unitConvert;

            this.resolvers = new List<IResolver>();
        }

        public FromJson(ITransaction transaction, IUnitConvert unitConvert, ISet<IClass> allowedClasses) : this(transaction, unitConvert) => this.AllowedClasses = allowedClasses;

        public void Resolve(Contains contains, long objectId) => this.resolvers.Add(new ContainsResolver(contains, objectId));

        public void Resolve(ContainedIn containedIn, long[] objectIds) => this.resolvers.Add(new ContainedInResolver(containedIn, objectIds));

        public void Resolve(Equals equals, long objectId) => this.resolvers.Add(new EqualsResolver(equals, objectId));

        public void Resolve(Pull pull, long objectId) => this.resolvers.Add(new PullResolver(pull, objectId));

        public void Resolve(Procedure procedure, IDictionary<string, long[]> collections, IDictionary<string, long> objects, long[][] pool) => this.resolvers.Add(new ProcedureResolver(procedure, collections, objects, pool));

        internal void Resolve(IResolver resolver) => this.resolvers.Add(resolver);

        public void Resolve()
        {
            var objectIds = new HashSet<long>();
            foreach (var resolver in this.resolvers)
            {
                resolver.Prepare(objectIds);
            }

            var objectById = this.transaction.Instantiate(objectIds).ToDictionary(v => v.Id);

            foreach (var resolver in this.resolvers)
            {
                resolver.Resolve(objectById);
            }
        }
    }
}
