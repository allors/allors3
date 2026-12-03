// <copyright file="In.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;

    internal abstract class ContainedIn : Predicate
    {
        protected static void AppendNotExists(ExtentStatement statement, string outerAlias, string table, string outerIdColumn, string relatedIdColumn, IEnumerable<IObject> objects, bool relationTable)
        {
            var innerAlias = statement.CreateAlias();
            statement.Append($" NOT EXISTS (SELECT 1 FROM {table} {innerAlias}");
            statement.Append($" WHERE {innerAlias}.{outerIdColumn} = {outerAlias}.{Mapping.ColumnNameForObject}");
            statement.Append(" AND " + statement.ContainedIn(innerAlias + "." + relatedIdColumn, objects, relationTable) + ")");
        }
    }
}
