// <copyright file="NotRoleContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;

    using Adapters;

    using Meta;

    internal sealed class NotRoleContainedInEnumerable : ContainedIn
    {
        private readonly IEnumerable<IObject> enumerable;
        private readonly IRoleType role;

        internal NotRoleContainedInEnumerable(ExtentFiltered extent, IRoleType role, IEnumerable<IObject> enumerable)
        {
            extent.CheckRole(role);
            PredicateAssertions.ValidateRoleContainedIn(role, enumerable);
            this.role = role;
            this.enumerable = enumerable;
        }

        internal override bool IsNotFilter => true;

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var relationType = this.role.RelationType;

            if (relationType.Multiplicity == Multiplicity.ManyToMany || !relationType.ExistExclusiveDatabaseClasses)
            {
                AppendNotExists(statement, alias, schema.TableNameForRelationByRelationType[relationType],
                    Mapping.RelationTableAssociationColumnNameFor(relationType), Mapping.RelationTableRoleColumnNameFor(relationType), this.enumerable, true);
            }
            else if (this.role.IsMany)
            {
                var roleClass = ((IComposite)this.role.ObjectType).ExclusiveDatabaseClass;
                AppendNotExists(statement, alias, schema.TableNameForObjectByClass[roleClass],
                    schema.ColumnNameByRelationType[relationType], Mapping.ColumnNameForObject, this.enumerable, false);
            }
            else
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.role.RelationType] + " IS NULL OR ");
                statement.Append(" NOT " + statement.ContainedIn(alias + "." + schema.ColumnNameByRelationType[this.role.RelationType], this.enumerable));
                statement.Append(" )");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
        }
    }
}
