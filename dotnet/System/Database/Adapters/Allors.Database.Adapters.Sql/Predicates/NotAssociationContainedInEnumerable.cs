// <copyright file="NotAssociationContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Text;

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

        private bool IsManyToOneInClassTable => this.association.RelationType.Multiplicity == Multiplicity.ManyToOne && this.association.RelationType.ExistExclusiveDatabaseClasses;

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var relationType = this.association.RelationType;

            if (this.IsManyToOneInClassTable)
            {
                var associationClass = this.association.ObjectType.ExclusiveDatabaseClass;
                statement.Append(" NOT " + statement.Exists(schema.TableNameForObjectByClass[associationClass],
                    schema.ColumnNameByRelationType[relationType], alias + "." + Mapping.ColumnNameForObject, Mapping.ColumnNameForObject, this.enumerable));
                return this.Include;
            }

            if (schema.TableTypeNameForObject != null)
            {
                if ((this.association.IsMany && relationType.RoleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses)
                {
                    var role = Mapping.RelationTableRoleColumnNameFor(relationType);
                    statement.Append(" NOT " + statement.Exists(schema.TableNameForRelationByRelationType[relationType], role, statement.GetAlias(this.association) + "." + role, Mapping.RelationTableAssociationColumnNameFor(relationType), this.enumerable));
                }
                else if (relationType.RoleType.IsMany)
                {
                    statement.Append(" NOT " + statement.Exists(alias + "." + schema.ColumnNameByRelationType[relationType], this.enumerable));
                }
                else
                {
                    statement.Append(" NOT " + statement.Exists(statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject, this.enumerable));
                }

                return this.Include;
            }

            var inStatement = new StringBuilder("0");
            foreach (var inObject in this.enumerable)
            {
                inStatement.Append(",");
                inStatement.Append(inObject.Id.ToString());
            }

            if ((this.association.IsMany && this.association.RelationType.RoleType.IsMany) || !this.association.RelationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " IS NULL OR ");
                statement.Append(" NOT " + statement.GetAlias(this.association) + "." + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " IN (\n");
                statement.Append(" SELECT " + Mapping.RelationTableRoleColumnNameFor(this.association.RelationType) + " FROM " + schema.TableNameForRelationByRelationType[this.association.RelationType] + " WHERE " + Mapping.RelationTableAssociationColumnNameFor(this.association.RelationType) + " IN (");
                statement.Append(inStatement.ToString());
                statement.Append(" )))\n");
            }
            else if (this.association.RelationType.RoleType.IsMany)
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IS NULL OR ");
                statement.Append(" NOT " + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IN (\n");
                statement.Append(inStatement.ToString());
                statement.Append(" ))\n");
            }
            else
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject + " IS NULL OR ");
                statement.Append(" NOT " + statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject + " IN (\n");
                statement.Append(inStatement.ToString());
                statement.Append(" ))\n");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
            if (!this.IsManyToOneInClassTable)
            {
                statement.UseAssociation(this.association);
            }
        }
    }
}
