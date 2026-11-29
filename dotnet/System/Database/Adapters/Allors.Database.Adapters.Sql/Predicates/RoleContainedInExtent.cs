// <copyright file="RoleContainedInExtent.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using Adapters;

    using Meta;

    internal sealed class RoleContainedInExtent : ContainedIn
    {
        private readonly SqlExtent inExtent;
        private readonly IRoleType role;

        internal RoleContainedInExtent(ExtentFiltered extent, IRoleType role, Allors.Database.Extent inExtent)
        {
            extent.CheckRole(role);
            PredicateAssertions.ValidateRoleContainedIn(role, inExtent);
            this.role = role;
            this.inExtent = ((Extent)inExtent).ContainedInExtent;
        }

        internal override bool BuildWhere(ExtentStatement statement, string alias)
        {
            var schema = statement.Mapping;
            var inStatement = statement.CreateChild(this.inExtent, this.role);

            inStatement.UseAssociation(this.role.AssociationType);

            if ((this.role.IsMany && this.role.RelationType.AssociationType.IsMany) || !this.role.RelationType.ExistExclusiveDatabaseClasses)
            {
                statement.Append(" (" + statement.GetAlias(this.role) + "." + Mapping.RelationTableRoleColumnNameFor(this.role.RelationType) + " IS NOT NULL AND ");
                statement.Append(" " + statement.GetAlias(this.role) + "." + Mapping.RelationTableAssociationColumnNameFor(this.role.RelationType) + " IN (");
                this.inExtent.BuildSql(inStatement);
                statement.Append(" ))");
            }
            else if (this.role.IsMany)
            {
                statement.Append(" (" + statement.GetAlias(this.role) + "." + Mapping.ColumnNameForObject + " IS NOT NULL AND ");
                statement.Append(" " + statement.GetAlias(this.role) + "." + Mapping.ColumnNameForObject + " IN (");
                this.inExtent.BuildSql(inStatement);
                statement.Append(" ))");
            }
            else
            {
                statement.Append(" (" + alias + "." + schema.ColumnNameByRelationType[this.role.RelationType] + " IS NOT NULL AND ");
                statement.Append(" " + alias + "." + schema.ColumnNameByRelationType[this.role.RelationType] + " IN (");
                this.inExtent.BuildSql(inStatement);
                statement.Append(" ))");
            }

            return this.Include;
        }

        internal override void Setup(ExtentStatement statement) => statement.UseRole(this.role);
    }
}
