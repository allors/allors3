// <copyright file="AssociationContains.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using Adapters;
    using Meta;

    internal sealed class AssociationContains : Predicate
    {
        private readonly IObject allorsObject;
        private readonly IAssociationType association;

        internal AssociationContains(ExtentFiltered extent, IAssociationType association, IObject allorsObject)
        {
            extent.CheckAssociation(association);
            PredicateAssertions.AssertAssociationContains(association, allorsObject);
            this.association = association;
            this.allorsObject = allorsObject;
        }

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;

            // Test all holders of the outer object together, including when a compound predicate negates the result.
            var innerAlias = statement.CreateAlias();
            statement.Append("\nEXISTS(\nSELECT 1\n");
            if ((this.association.IsMany && this.association.RoleType.IsMany) || !this.association.RelationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append("FROM " + schema.TableNameForRelationByRelationType[this.association.RelationType] + " " + innerAlias + "\n");
                statement.Append("WHERE " + innerAlias + "." + Mapping.ColumnNameForAssociation + "=" + this.allorsObject.Strategy.ObjectId + "\n");
                statement.Append("AND " + innerAlias + "." + Mapping.ColumnNameForRole + "=" + alias + "." + Mapping.ColumnNameForObject + "\n");
            }
            else
            {
                statement.Append("FROM " + schema.TableNameForObjectByClass[this.association.ObjectType.ExclusiveDatabaseClass] + " " + innerAlias + "\n");
                statement.Append("WHERE " + innerAlias + "." + Mapping.ColumnNameForObject + "=" + this.allorsObject.Strategy.ObjectId + "\n");
                statement.Append("AND " + innerAlias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + "=" + alias + "." + Mapping.ColumnNameForObject + "\n");
            }

            statement.Append(")");
            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
            // The association is to-many, and its EXISTS needs no join.
        }
    }
}
