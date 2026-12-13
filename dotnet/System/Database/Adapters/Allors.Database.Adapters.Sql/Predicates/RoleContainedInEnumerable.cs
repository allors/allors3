// <copyright file="RoleContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Text;

    using Adapters;

    using Meta;

    internal sealed class RoleContainedInEnumerable : ContainedIn
    {
        private readonly IEnumerable<IObject> enumerable;
        private readonly IRoleType role;

        internal RoleContainedInEnumerable(ExtentFiltered extent, IRoleType role, IEnumerable<IObject> enumerable)
        {
            extent.CheckRole(role);
            PredicateAssertions.ValidateRoleContainedIn(role, enumerable);
            this.role = role;
            this.enumerable = enumerable;
        }

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var relationType = this.role.RelationType;

            if (this.role.IsMany)
            {
                // Test all roles of the outer object together, including when a compound predicate negates the result.
                var key = alias + "." + Mapping.ColumnNameForObject;
                if (relationType.AssociationType.IsMany || !relationType.ExistExclusiveDatabaseClasses)
                {
                    statement.Append(" " + statement.Exists(schema.TableNameForRelationByRelationType[relationType],
                        Mapping.RelationTableAssociationColumnNameFor(relationType), key, Mapping.RelationTableRoleColumnNameFor(relationType), this.enumerable));
                }
                else
                {
                    var roleClass = ((IComposite)this.role.ObjectType).ExclusiveDatabaseClass;
                    statement.Append(" " + statement.Exists(schema.TableNameForObjectByClass[roleClass],
                        schema.ColumnNameByRelationType[relationType], key, Mapping.ColumnNameForObject, this.enumerable));
                }

                return this.Include;
            }

            if (schema.TableTypeNameForObject != null)
            {
                var column = !relationType.ExistExclusiveDatabaseClasses
                    ? statement.GetAlias(this.role) + "." + Mapping.RelationTableRoleColumnNameFor(relationType)
                    : alias + "." + schema.ColumnNameByRelationType[relationType];

                statement.Append(" " + statement.Exists(column, this.enumerable));
                return this.Include;
            }

            var inStatement = new StringBuilder("0");
            foreach (var inObject in this.enumerable)
            {
                inStatement.Append(",");
                inStatement.Append(inObject.Id);
            }

            if (!relationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + statement.GetAlias(this.role) + "." + Mapping.RelationTableRoleColumnNameFor(this.role.RelationType) + " IS NOT NULL AND ");
                statement.Append(" " + statement.GetAlias(this.role) + "." + Mapping.RelationTableRoleColumnNameFor(this.role.RelationType) + " IN (");
                statement.Append(inStatement.ToString());
                statement.Append(" ))");
            }
            else
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.role.RelationType] + " IS NOT NULL AND ");
                statement.Append(" " + alias + "." + schema.ColumnNameByRelationType[this.role.RelationType] + " IN (");
                statement.Append(inStatement.ToString());
                statement.Append(" ))");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
            if (this.role.IsOne)
            {
                statement.UseRole(this.role);
            }
        }
    }
}
