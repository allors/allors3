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
            var relationType = this.association.RelationType;

            if (relationType.Multiplicity == Multiplicity.ManyToMany || !relationType.ExistExclusiveDatabaseClasses)
            {
                AppendNotExists(statement, alias, schema.TableNameForRelationByRelationType[relationType],
                    Mapping.RelationTableRoleColumnNameFor(relationType), Mapping.RelationTableAssociationColumnNameFor(relationType), this.enumerable, true);
            }
            else if (relationType.RoleType.IsMany)
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.association.RelationType] + " IS NULL OR ");
                statement.Append(" NOT " + statement.ContainedIn(alias + "." + schema.ColumnNameByRelationType[this.association.RelationType], this.enumerable));
                statement.Append(" )\n");
            }
            else
            {
                var associationClass = this.association.ObjectType.ExclusiveDatabaseClass;
                AppendNotExists(statement, alias, schema.TableNameForObjectByClass[associationClass],
                    schema.ColumnNameByRelationType[relationType], Mapping.ColumnNameForObject, this.enumerable, false);
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
        }
    }
}
