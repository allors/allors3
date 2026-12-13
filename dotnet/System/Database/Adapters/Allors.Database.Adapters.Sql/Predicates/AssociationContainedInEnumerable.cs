// <copyright file="AssociationContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Text;

    using Adapters;

    using Meta;

    internal sealed class AssociationContainedInEnumerable : ContainedIn
    {
        private readonly IAssociationType association;
        private readonly IEnumerable<IObject> enumerable;

        internal AssociationContainedInEnumerable(ExtentFiltered extent, IAssociationType association, IEnumerable<IObject> enumerable)
        {
            extent.CheckAssociation(association);
            PredicateAssertions.AssertAssociationContainedIn(association, this.enumerable);
            this.association = association;
            this.enumerable = enumerable;
        }

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var relationType = this.association.RelationType;

            if (this.association.IsMany)
            {
                // Test all holders of the outer object together, including when a compound predicate negates the result.
                var key = alias + "." + Mapping.ColumnNameForObject;
                if (relationType.RoleType.IsMany || !relationType.ExistExclusiveDatabaseClasses)
                {
                    statement.Append(" " + statement.Exists(schema.TableNameForRelationByRelationType[relationType],
                        Mapping.RelationTableRoleColumnNameFor(relationType), key, Mapping.RelationTableAssociationColumnNameFor(relationType), this.enumerable));
                }
                else
                {
                    statement.Append(" " + statement.Exists(schema.TableNameForObjectByClass[this.association.ObjectType.ExclusiveDatabaseClass],
                        schema.ColumnNameByRelationType[relationType], key, Mapping.ColumnNameForObject, this.enumerable));
                }

                return this.Include;
            }

            if (schema.TableTypeNameForObject != null)
            {
                var column = !relationType.ExistExclusiveDatabaseClasses
                    ? statement.GetAlias(this.association) + "." + Mapping.RelationTableAssociationColumnNameFor(relationType)
                    : relationType.RoleType.IsMany
                        ? alias + "." + schema.ColumnNameByRelationType[relationType]
                        : statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject;

                statement.Append(" " + statement.Exists(column, this.enumerable));
                return this.Include;
            }

            var inStatement = new StringBuilder("0");
            foreach (var inObject in this.enumerable)
            {
                inStatement.Append(",");
                inStatement.Append(inObject.Id.ToString());
            }

            if (!relationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.RelationTableAssociationColumnNameFor(this.association.RelationType) + " IS NOT NULL AND ");
                statement.Append(" " + statement.GetAlias(this.association) + "." + Mapping.RelationTableAssociationColumnNameFor(this.association.RelationType) + " IN (\n");
                statement.Append(inStatement.ToString());
                statement.Append(" ))\n");
            }
            else if (this.association.RelationType.RoleType.IsMany)
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IS NOT NULL AND ");
                statement.Append(" " + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IN (\n");
                statement.Append(inStatement.ToString());
                statement.Append(" ))\n");
            }
            else
            {
                statement.Append(" (" + statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject + " IS NOT NULL AND ");
                statement.Append(" " + statement.GetAlias(this.association) + "." + Mapping.ColumnNameForObject + " IN (\n");
                statement.Append(inStatement.ToString());
                statement.Append(" ))\n");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
            if (this.association.IsOne)
            {
                statement.UseAssociation(this.association);
            }
        }
    }
}
