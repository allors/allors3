// <copyright file="NotRoleContainedInEnumerable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Text;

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

        private bool IsOneToManyInClassTable => this.role.RelationType.Multiplicity == Multiplicity.OneToMany && this.role.RelationType.ExistExclusiveDatabaseClasses;

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var relationType = this.role.RelationType;

            if (this.IsOneToManyInClassTable)
            {
                var roleClass = ((IComposite)this.role.ObjectType).ExclusiveDatabaseClass;
                statement.Append(" NOT " + statement.Exists(schema.TableNameForObjectByClass[roleClass],
                    schema.ColumnNameByRelationType[relationType], alias + "." + Mapping.ColumnNameForObject, Mapping.ColumnNameForObject, this.enumerable));
                return this.Include;
            }

            if (schema.TableTypeNameForObject != null)
            {
                if ((this.role.IsMany && relationType.AssociationType.IsMany) || !relationType.ExistExclusiveDatabaseClasses)
                {
                    statement.Append(" NOT " + statement.Exists(schema.TableNameForRelationByRelationType[relationType], Mapping.ColumnNameForAssociation, this.role.SingularFullName + "_R." + Mapping.ColumnNameForAssociation, Mapping.ColumnNameForRole, this.enumerable));
                }
                else
                {
                    statement.Append(" NOT " + statement.Exists(alias + "." + schema.ColumnNameByRelationType[relationType], this.enumerable));
                }

                return this.Include;
            }

            var inStatement = new StringBuilder("0");
            foreach (var inObject in this.enumerable)
            {
                inStatement.Append(",");
                inStatement.Append(inObject.Id);
            }

            if ((this.role.IsMany && this.role.RelationType.AssociationType.IsMany) || !this.role.RelationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + this.role.SingularFullName + "_R." + Mapping.ColumnNameForRole + " IS NULL OR ");
                statement.Append(" NOT " + this.role.SingularFullName + "_R." + Mapping.ColumnNameForAssociation + " IN (");
                statement.Append(" SELECT " + Mapping.ColumnNameForAssociation + " FROM " + schema.TableNameForRelationByRelationType[this.role.RelationType] + " WHERE " + Mapping.ColumnNameForRole + " IN (");
                statement.Append(inStatement.ToString());
                statement.Append(" )))");
            }
            else
            {
                statement.Append(" (" + schema.ColumnNameByRelationType[this.role.RelationType] + " IS NULL OR ");
                statement.Append(" NOT " + schema.ColumnNameByRelationType[this.role.RelationType] + " IN (");
                statement.Append(inStatement.ToString());
                statement.Append(" ))");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement)
        {
            if (!this.IsOneToManyInClassTable)
            {
                statement.UseRole(this.role);
            }
        }
    }
}
