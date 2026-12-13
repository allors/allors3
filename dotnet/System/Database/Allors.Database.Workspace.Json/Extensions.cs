// <copyright file="FromJsonVisitor.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Allors.Protocol.Json;
    using Meta;
    using Pull = Allors.Protocol.Json.Data.Pull;
    using Select = Data.Select;

    public static class Extensions
    {
        public static IComposite FindComposite(this IMetaPopulation @this, string tag) => tag != null ? (IComposite)@this.FindByTag(tag): null;

        public static IAssociationType FindAssociationType(this IMetaPopulation @this, string tag) => tag != null ? ((IRelationType)@this.FindByTag(tag)).AssociationType : null;

        public static IRoleType FindRoleType(this IMetaPopulation @this, string tag) => tag != null ? ((IRelationType)@this.FindByTag(tag)).RoleType : null;

        internal static IComposite FindComposite(this IMetaPopulation model, string tag, string where, ISet<IClass> allowedClasses, bool allowId = false)
        {
            if (tag == null)
            {
                return null;
            }

            var meta = (allowId && Guid.TryParse(tag, out var id) ? model.FindById(id) : model.FindByTag(tag))
                ?? throw new InvalidRequestException($"{where} names the tag '{tag}', which the model does not know.");
            var composite = meta as IComposite ?? throw new InvalidRequestException($"{where} names the tag '{tag}', which is not the tag of an object type.");
            if (allowedClasses != null && !composite.Classes.Any(allowedClasses.Contains))
            {
                throw new InvalidRequestException($"{where} names the object type {composite.Name}, which has no class in this workspace.");
            }

            return composite;
        }

        public static Data.Pull[] FromJson(this Pull[] pulls, ITransaction transaction, IUnitConvert unitConvert) => pulls.FromJson(transaction, unitConvert, null);

        public static Data.Pull[] FromJson(this Pull[] pulls, ITransaction transaction, IUnitConvert unitConvert, ISet<IClass> allowedClasses)
        {
            var fromJson = new FromJson(transaction, unitConvert, allowedClasses);

            var result = pulls.Select(v =>
            {
                var fromJsonVisitor = new FromJsonVisitor(fromJson);
                v.Accept(fromJsonVisitor);
                return fromJsonVisitor.Pull;
            }).ToArray();
            fromJson.Resolve();
            return result;
        }

        public static Data.IExtent FromJson(this Allors.Protocol.Json.Data.Extent extent, ITransaction transaction, IUnitConvert unitConvert)
        {
            var fromJson = new FromJson(transaction, unitConvert);
            var fromJsonVisitor = new FromJsonVisitor(fromJson);
            extent.Accept(fromJsonVisitor);
            fromJson.Resolve();
            return fromJsonVisitor.Extent;
        }

        public static Select FromJson(this Allors.Protocol.Json.Data.Select @select, ITransaction transaction, IUnitConvert unitConvert)
        {
            var fromJson = new FromJson(transaction, unitConvert);
            var fromJsonVisitor = new FromJsonVisitor(fromJson);
            @select.Accept(fromJsonVisitor);
            fromJson.Resolve();
            return fromJsonVisitor.Select;
        }

        public static Data.Procedure FromJson(this Allors.Protocol.Json.Data.Procedure procedure, ITransaction transaction, IUnitConvert unitConvert)
        {
            var fromJson = new FromJson(transaction, unitConvert);
            var fromJsonVisitor = new FromJsonVisitor(fromJson);
            procedure.Accept(fromJsonVisitor);
            fromJson.Resolve();
            return fromJsonVisitor.Procedure;
        }

        public static Pull ToJson(this Data.Pull pull, IUnitConvert unitConvert)
        {
            var toJsonVisitor = new ToJsonVisitor(unitConvert);
            pull.Accept(toJsonVisitor);
            return toJsonVisitor.Pull;
        }

        public static Allors.Protocol.Json.Data.Extent ToJson(this Data.IExtent extent, IUnitConvert unitConvert)
        {
            var toJsonVisitor = new ToJsonVisitor(unitConvert);
            extent.Accept(toJsonVisitor);
            return toJsonVisitor.Extent;
        }

        public static Allors.Protocol.Json.Data.Select ToJson(this Select extent, IUnitConvert unitConvert)
        {
            var toJsonVisitor = new ToJsonVisitor(unitConvert);
            extent.Accept(toJsonVisitor);
            return toJsonVisitor.Select;
        }
    }
}
