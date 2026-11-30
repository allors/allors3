// <copyright file="SchemaTable.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System.Collections.Generic;

    public class SchemaTable
    {
        public SchemaTable(Schema schema, string name)
        {
            this.Schema = schema;
            this.Name = name;

            this.ColumnByLowercaseColumnName = new Dictionary<string, SchemaTableColumn>();
        }

        public string Name { get; }

        internal int PrimaryKeyColumnCount { get; init; }

        internal bool PrimaryKeyIsDeferrable { get; init; }

        internal bool IsUnlogged { get; init; }

        internal bool HasRowSecurity { get; init; }

        /// <summary>
        /// What the table carries next to its columns and its primary key, each with its kind as a message
        /// shows it, such as "a trigger".
        /// </summary>
        internal List<(string Kind, string Name)> OtherObjects { get; } = new List<(string Kind, string Name)>();

        /// <summary>
        /// The partitions of the table that are unlogged, each by its schema and its name.
        /// </summary>
        internal List<string> UnloggedPartitions { get; } = new List<string>();

        /// <summary>
        /// The columns that a partition does not let be NULL where the table does, each with the partition by its
        /// schema and its name.
        /// </summary>
        internal List<(string Column, string Partition)> NotNullColumnsOfPartitions { get; } = new List<(string Column, string Partition)>();

        public Dictionary<string, SchemaTableColumn> ColumnByLowercaseColumnName { get; }

        public Schema Schema { get; }

        public SchemaTableColumn GetColumn(string columnName)
        {
            this.ColumnByLowercaseColumnName.TryGetValue(columnName.ToLowerInvariant(), out var tableColumn);
            return tableColumn;
        }

        public override string ToString() => this.Name;
    }
}
