// <copyright file="Validation.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using static Mapping;

    public class Validation : Sql.Validation
    {
        public HashSet<string> MissingTableNames { get; }
        public HashSet<SchemaTable> InvalidTables { get; }

        /// <summary>
        /// The tables of the schema whose names start with the prefix of the adapter and that the model lacks, by
        /// their names as PostgreSQL stores them, without the schema.
        /// </summary>
        public HashSet<string> ObsoleteTableNames { get; }

        private readonly Mapping mapping;

        // The lines of the message for each invalid table: its columns, and its primary key.
        private readonly Dictionary<SchemaTable, List<string>> linesByInvalidTable;

        public Validation(Database database)
        {
            this.Database = database;
            this.mapping = (Mapping)database.Mapping;
            this.Schema = new Schema(database);

            this.MissingTableNames = new HashSet<string>();
            this.InvalidTables = new HashSet<SchemaTable>();
            this.ObsoleteTableNames = new HashSet<string>(StringComparer.Ordinal);
            this.linesByInvalidTable = new Dictionary<SchemaTable, List<string>>();

            this.Validate();

            this.IsValid =
                this.MissingTableNames.Count == 0 &&
                this.InvalidTables.Count == 0 &&
                this.ObsoleteTableNames.Count == 0;
        }

        public override bool IsValid { get; }

        public Database Database { get; }

        public Schema Schema { get; }

        public override string Message
        {
            get
            {
                var message = new StringBuilder();

                Append(message, "Missing Tables", this.MissingTableNames.Select(v => (v, this.mapping.Describe(v), Enumerable.Empty<string>())));
                Append(message, "Obsolete Tables", this.ObsoleteTableNames.OrderBy(v => v, StringComparer.Ordinal).Select(v => (this.Database.SchemaName + "." + v, DescribeObsoleteTable(this.Database.MetaPopulation, v), Enumerable.Empty<string>())));
                Append(message, "Invalid Tables", this.InvalidTables.Select(v => (v.Name, this.mapping.Describe(v.Name), (IEnumerable<string>)this.linesByInvalidTable[v])));

                return message.ToString();
            }
        }

        private void Validate()
        {
            var metaPopulation = this.Database.MetaPopulation;

            // The names of the tables of the model, without the schema.
            var tableNames = new HashSet<string>(StringComparer.Ordinal) { Mapping.ObjectsTableName };

            // Objects Table
            var objectsTable = this.Schema.GetStoredTable(this.mapping.TableNameForObjects);
            if (objectsTable == null)
            {
                this.MissingTableNames.Add(this.mapping.TableNameForObjects);
            }
            else
            {
                var columns = new[]
                {
                    (Sql.Mapping.ColumnNameForObject, SqlTypeForObject, DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForObject)),
                    (Sql.Mapping.ColumnNameForClass, SqlTypeForClass, DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForClass)),
                    (Sql.Mapping.ColumnNameForVersion, SqlTypeForVersion, DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForVersion)),
                };

                this.ValidateColumns(objectsTable, columns, DescribeObjectsTableColumn);
                this.ValidateObjectPrimaryKey(objectsTable);
                this.ValidateProperties(objectsTable, columns, new[] { Sql.Mapping.ColumnNameForObject }, Sql.Mapping.ColumnNameForObject);

                // Init numbers the objects from 1 up: an id of 0 is no object, and a negative id is one of a workspace.
                if (objectsTable.GetColumn(Sql.Mapping.ColumnNameForObject) is { IsIdentity: true } identity &&
                    (identity.IdentityStart != 1 || identity.IdentityIncrement != 1 || identity.IdentityCycles))
                {
                    this.AddLines(objectsTable, new[] { $"{Sql.Mapping.ColumnNameForObject} needs an identity with START WITH 1, INCREMENT BY 1 and NO CYCLE: {DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForObject)}" });
                }
            }

            // Object Tables
            foreach (var @class in metaPopulation.DatabaseClasses)
            {
                var tableName = this.mapping.TableNameForObjectByClass[@class];
                tableNames.Add(Mapping.TableNameFor(@class));
                var table = this.Schema.GetStoredTable(tableName);

                if (table == null)
                {
                    this.MissingTableNames.Add(tableName);
                }
                else
                {
                    var columns = new List<(string, string, string)>
                    {
                        (Sql.Mapping.ColumnNameForObject, SqlTypeForObject, DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForObject)),
                        (Sql.Mapping.ColumnNameForClass, SqlTypeForClass, DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForClass)),
                    };

                    foreach (var associationType in @class.DatabaseAssociationTypes)
                    {
                        var relationType = associationType.RelationType;
                        var roleType = relationType.RoleType;
                        if (!(associationType.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses
                            && roleType.IsMany)
                        {
                            columns.Add((this.mapping.ColumnNameByRelationType[relationType], SqlTypeForObject, DescribeAssociation(relationType)));
                        }
                    }

                    foreach (var roleType in @class.DatabaseRoleTypes)
                    {
                        var relationType = roleType.RelationType;
                        var associationType = relationType.AssociationType;
                        if (roleType.ObjectType.IsUnit)
                        {
                            columns.Add((this.mapping.ColumnNameByRelationType[relationType], this.mapping.GetSqlType(relationType.RoleType), DescribeRole(relationType)));
                        }
                        else if (!(associationType.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses && !roleType.IsMany)
                        {
                            columns.Add((this.mapping.ColumnNameByRelationType[relationType], SqlTypeForObject, DescribeRole(relationType)));
                        }
                    }

                    this.ValidateColumns(table, columns, v => DescribeObsoleteClassTableColumn(metaPopulation, v));
                    this.ValidateObjectPrimaryKey(table);
                    this.ValidateProperties(table, columns, new[] { Sql.Mapping.ColumnNameForObject }, null);
                }
            }

            // Relation Tables
            foreach (var relationType in metaPopulation.DatabaseRelationTypes)
            {
                var associationType = relationType.AssociationType;
                var roleType = relationType.RoleType;

                if (!roleType.ObjectType.IsUnit &&
                    ((associationType.IsMany && roleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses))
                {
                    var tableName = this.mapping.TableNameForRelationByRelationType[relationType];
                    tableNames.Add(Mapping.TableNameFor(relationType));
                    var table = this.Schema.GetStoredTable(tableName);

                    if (table == null)
                    {
                        this.MissingTableNames.Add(tableName);
                    }
                    else
                    {
                        var associationColumnName = this.mapping.NormalizeName(Mapping.RelationTableAssociationColumnNameFor(relationType));
                        var roleColumnName = this.mapping.NormalizeName(Mapping.RelationTableRoleColumnNameFor(relationType));
                        var columns = new[]
                        {
                            (associationColumnName, SqlTypeForObject, DescribeRelationTableAssociation(relationType)),
                            (roleColumnName, SqlTypeForObject, DescribeRelationTableRole(relationType)),
                        };

                        this.ValidateColumns(table, columns, v => DescribeObsoleteRelationTableColumn(metaPopulation, v));

                        var associationColumn = table.GetColumn(associationColumnName);
                        var roleColumn = table.GetColumn(roleColumnName);
                        if (associationColumn != null && roleColumn != null &&
                            !HasRelationPrimaryKey(roleType, table.PrimaryKeyColumnCount, associationColumn.PrimaryKeyOrdinal, roleColumn.PrimaryKeyOrdinal))
                        {
                            this.AddLines(table, new[] { PrimaryKeyLine(roleType, table.ColumnByLowercaseColumnName.Values.Select(v => (v.Name, v.PrimaryKeyOrdinal)), associationColumnName, roleColumnName) });
                        }

                        if (roleType.IsOne && table.PrimaryKeyIsDeferrable)
                        {
                            this.AddLines(table, new[] { "the primary key must be NOT DEFERRABLE so ON CONFLICT can set the role" });
                        }

                        this.ValidateProperties(table, columns, roleType.IsOne ? new[] { associationColumnName } : new[] { associationColumnName, roleColumnName }, null);
                    }
                }
            }

            // The tables of the adapter that the model lacks, by the names that PostgreSQL stores: a table whose
            // name differs from the prefix only in case is not one of them.
            foreach (var storedTableName in this.Schema.StoredTableNames)
            {
                if (storedTableName.StartsWith(Mapping.Prefix, StringComparison.Ordinal) && !tableNames.Contains(storedTableName))
                {
                    this.ObsoleteTableNames.Add(storedTableName);
                }
            }
        }

        // The primary key of the objects table and of the table of a class is on the id of the object.
        private void ValidateObjectPrimaryKey(SchemaTable table)
        {
            var objectColumn = table.GetColumn(Sql.Mapping.ColumnNameForObject);
            if (objectColumn != null && (table.PrimaryKeyColumnCount != 1 || objectColumn.PrimaryKeyOrdinal != 1))
            {
                this.AddLines(table, new[] { PrimaryKeyLine(table.ColumnByLowercaseColumnName.Values.Select(v => (v.Name, v.PrimaryKeyOrdinal)), Sql.Mapping.ColumnNameForObject) });
            }
        }

        // The adapter owns its tables. A table is invalid when it is not as Init creates it: when a column has a
        // property that Init does not give it, when the table is unlogged or has row level security, and when it
        // carries a trigger, a rule, a constraint next to its primary key, a unique index or a policy. An unlogged
        // objects table is empty after a crash, while the tables of the classes keep their rows.
        private void ValidateProperties(SchemaTable table, IEnumerable<(string Name, string SqlType, string Description)> columns, string[] keyColumns, string identityColumn)
        {
            var propertiesByColumn = table.ColumnByLowercaseColumnName.ToDictionary(v => v.Key, v => (v.Value.IsNotNull, v.Value.HasDefault, v.Value.IsGenerated, v.Value.IsIdentity));
            var lines = CompareColumnProperties(
                columns.Select(v => (this.mapping.NormalizeName(v.Name), v.Description)),
                propertiesByColumn,
                keyColumns.Select(this.mapping.NormalizeName).ToArray(),
                identityColumn,
                "generated column");

            if (table.IsUnlogged)
            {
                lines.Add("the table is UNLOGGED and needs to be LOGGED");
            }

            if (table.HasRowSecurity)
            {
                lines.Add("row level security is on and needs to be off");
            }

            lines.AddRange(table.OtherObjects.Select(v => $"{v.Name} is {v.Kind}: the adapter creates none"));
            lines.AddRange(table.UnloggedPartitions.Select(v => $"the partition {v} is UNLOGGED and needs to be LOGGED"));

            // A column of the key does not allow NULL in the table either. A column that is not of the model is
            // named as obsolete.
            var descriptionByColumn = columns.ToDictionary(v => this.mapping.NormalizeName(v.Name), v => v.Description);
            var keys = keyColumns.Select(this.mapping.NormalizeName).ToArray();
            foreach (var (column, partition) in table.NotNullColumnsOfPartitions)
            {
                var name = this.mapping.NormalizeName(column);
                if (!keys.Contains(name) && descriptionByColumn.TryGetValue(name, out var description))
                {
                    lines.Add($"{name} is NOT NULL on partition {partition} and needs to allow NULL: {description}");
                }
            }

            this.AddLines(table, lines);
        }

        // The table is invalid when its columns are not those of the model: the full set, with their types.
        private void ValidateColumns(SchemaTable table, IEnumerable<(string Name, string SqlType, string Description)> columns, Func<string, string> describeObsolete)
        {
            var sqlTypeByColumn = table.ColumnByLowercaseColumnName.ToDictionary(v => v.Key, v => v.Value.SqlType);
            var expected = columns.Select(v => (this.mapping.NormalizeName(v.Name), v.SqlType, v.Description));
            this.AddLines(table, CompareColumns(expected, sqlTypeByColumn, describeObsolete));
        }

        private void AddLines(SchemaTable table, IReadOnlyCollection<string> lines)
        {
            if (lines.Count == 0)
            {
                return;
            }

            this.InvalidTables.Add(table);
            if (!this.linesByInvalidTable.TryGetValue(table, out var tableLines))
            {
                tableLines = new List<string>();
                this.linesByInvalidTable.Add(table, tableLines);
            }

            tableLines.AddRange(lines);
        }
    }
}
