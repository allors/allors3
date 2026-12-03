// <copyright file="NotAssociationContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;

    using Adapters;

    using Meta;

    internal sealed class NotAssociationContainedInEnumerable : ContainedIn
    {
        private readonly IAssociationType association;
        private readonly IEnumerable<IObject> enumerable;

        internal NotAssociationContainedInEnumerable(ExtentFiltered extent, IAssociationType association, IEnumerable<IObject> enumerable)
        {
            extent.CheckAssociation(association);
            PredicateAssertions.AssertAssociationContainedIn(association, this.enumerable);
            this.association = association;
            this.enumerable = enumerable;
        }

        internal override bool IsNotFilter => true;

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;

            if ((this.association.IsMany && this.association.RelationType.RoleType.IsMany) || !this.association.RelationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " IS NULL OR ");
                statement.Append(" NOT " + statement.GetAlias(this.association) + "." + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " IN (\n");
                statement.Append(" SELECT " + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " FROM " + schema.TableNameForRelationByRelationType[this.association.RelationType] + " WHERE " + statement.ContainedIn(Mapping.RelationTableAssociationColumnNameFor(this.association.RelationType), this.enumerable));
                statement.Append(" ))\n");
            }
            else if (this.association.RelationType.RoleType.IsMany)
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IS NULL OR ");
                statement.Append(" NOT " + statement.ContainedIn(alias + "." + schema.ColumnNameByRelationType[this.association.RelationType], this.enumerable));
                statement.Append(" )\n");
            }
            else
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject + " IS NULL OR ");
                statement.Append(" NOT " + statement.ContainedIn(statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject, this.enumerable));
                statement.Append(" )\n");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement) => statement.UseAssociation(this.association);
    }
}
