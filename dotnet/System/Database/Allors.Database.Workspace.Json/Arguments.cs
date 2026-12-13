// <copyright file="PermissionsWriter.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Allors.Protocol.Json;
    using Data;
    using Meta;

    public class Arguments : IArguments
    {
        private readonly IDictionary<string, object> arguments;
        private readonly IUnitConvert unitConvert;
        private readonly IMetaPopulation metaPopulation;
        private readonly ISet<IClass> allowedClasses;

        public Arguments(IDictionary<string, object> arguments, IUnitConvert unitConvert)
        {
            this.arguments = arguments;
            this.unitConvert = unitConvert;
        }

        internal Arguments(IDictionary<string, object> arguments, FromJson fromJson) : this(arguments, fromJson.UnitConvert)
        {
            this.metaPopulation = fromJson.MetaPopulation;
            this.allowedClasses = fromJson.AllowedClasses;
        }

        public bool HasArgument(string name) => this.arguments.ContainsKey(name);

        public object ResolveUnit(string tag, string name) => this.unitConvert.UnitFromJson(tag, this.arguments[name]);

        public object[] ResolveUnits(string tag, string name) => ((object[])this.arguments[name]).Select(v => this.unitConvert.UnitFromJson(tag, v)).ToArray();

        public long? ResolveObject(string name) => this.unitConvert.LongFromJson(this.arguments[name]);

        public long[] ResolveObjects(string name) => this.unitConvert.LongArrayFromJson(this.arguments[name]);

        public string ResolveMetaObject(string name)
        {
            string value;
            try
            {
                value = this.unitConvert.StringFromJson(this.arguments[name]);
            }
            catch (Exception e) when (this.metaPopulation != null && (e is InvalidCastException || e is InvalidOperationException))
            {
                throw new InvalidRequestException($"The InstanceOf predicate needs an object type in the argument '{name}'.");
            }

            if (this.metaPopulation != null)
            {
                // InstanceOf takes the only meta-object argument allowed in a pull, including a prepared extent.
                if (value == null)
                {
                    throw new InvalidRequestException($"The InstanceOf predicate needs an object type in the argument '{name}'.");
                }

                this.metaPopulation.FindComposite(value, "The InstanceOf predicate", this.allowedClasses, allowId: true);
            }

            return value;
        }
    }
}
