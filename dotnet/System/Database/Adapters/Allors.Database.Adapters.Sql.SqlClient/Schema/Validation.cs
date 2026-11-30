// <copyright file="Validation.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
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
        /// their names as SQL Server stores them, without the schema.
        /// </summary>
        public HashSet<string> ObsoleteTableNames { get; }

        public HashSet<string> MissingTableTypeNames { get; }
        public HashSet<SchemaTableType> InvalidTableTypes { get; }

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

            this.MissingTableTypeNames = new HashSet<string>();
            this.InvalidTableTypes = new HashSet<SchemaTableType>();

            this.Validate();

            this.HasValidSchema =
                this.MissingTableNames.Count == 0 &
                this.InvalidTables.Count == 0 &
                this.ObsoleteTableNames.Count == 0 &
                this.MissingTableTypeNames.Count == 0 &
                this.InvalidTableTypes.Count == 0;

            this.IsValid = this.Schema.AllowsSnapshotIsolation & this.Schema.MayViewDefinitions & this.HasValidSchema;
        }

        public override bool IsValid { get; }

        /// <summary>
        /// Whether the tables and the table types are as Init creates them, whatever the database allows.
        /// </summary>
        internal bool HasValidSchema { get; }

        public Database Database { get; }

        public Schema Schema { get; }

        public override string Message
        {
            get
            {
                var message = new StringBuilder();

                if (!this.Schema.AllowsSnapshotIsolation || !this.Schema.MayViewDefinitions)
                {
                    message.Append("Database:\n");
                    if (!this.Schema.AllowsSnapshotIsolation)
                    {
                        message.Append("- ALLOW_SNAPSHOT_ISOLATION needs to be ON: a transaction of the adapter is a snapshot transaction\n");
                    }

                    if (!this.Schema.MayViewDefinitions)
                    {
                        message.Append("- Grant VIEW DEFINITION on the database and remove narrower denials of metadata visibility for the login or its roles so validation can see every security policy.\n");
                    }
                }

                Append(message, "Missing Tables", this.MissingTableNames.Select(v => (v, this.mapping.Describe(v), Enumerable.Empty<string>())));
                Append(message, "Obsolete Tables", this.ObsoleteTableNames.OrderBy(v => v, StringComparer.Ordinal).Select(v => ($"{this.Database.SchemaName}.{v}", DescribeObsoleteTable(this.Database.MetaPopulation, v), Enumerable.Empty<string>())));
                Append(message, "Invalid Tables", this.InvalidTables.Select(v => (v.Name, this.mapping.Describe(v.Name), (IEnumerable<string>)this.linesByInvalidTable[v])));

                if (this.MissingTableTypeNames.Count > 0)
                {
                    message.Append("Missing Table Types:\n");
                    foreach (var missingTableType in this.MissingTableTypeNames)
                    {
                        message.Append($"- {missingTableType}:\n");
                    }
                }

                if (this.InvalidTableTypes.Count > 0)
                {
                    message.Append("Invalid Table Types:\n");
                    foreach (var invalidTableType in this.InvalidTableTypes)
                    {
                        message.Append($"- {invalidTableType.Name}:\n");
                    }
                }

                return message.ToString();
            }
        }

        private void Validate()
        {
            var metaPopulation = this.Database.MetaPopulation;

            // The names of the tables of the model, without the schema.
            var tableNames = new HashSet<string>(StringComparer.Ordinal) { Mapping.ObjectsTableName };

            // Objects Table
            var objectsTable = this.Schema.GetTable(this.mapping.TableNameForObjects);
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
                if (objectsTable.GetColumn(Sql.Mapping.ColumnNameForObject) is { IsIdentity: true } && !this.Schema.HasObjectIdentitySettings)
                {
                    this.AddLines(objectsTable, new[] { $"{Sql.Mapping.ColumnNameForObject} needs IDENTITY(1,1): {DescribeObjectsTableColumn(Sql.Mapping.ColumnNameForObject)}" });
                }
            }

            // Object Tables
            foreach (var @class in metaPopulation.DatabaseClasses)
            {
                var tableName = this.mapping.TableNameForObjectByClass[@class];
                tableNames.Add(Mapping.TableNameFor(@class));
                var table = this.Schema.GetTable(tableName);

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
                    var table = this.Schema.GetTable(tableName);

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

                        this.ValidateProperties(table, columns, roleType.IsOne ? new[] { associationColumnName } : new[] { associationColumnName, roleColumnName }, null);
                    }
                }
            }

            // The tables of the adapter that the model lacks, by the names that SQL Server stores: a table whose
            // name differs from the prefix only in case is not one of them.
            foreach (var storedTableName in this.Schema.StoredTableNames)
            {
                if (storedTableName.StartsWith(Mapping.Prefix, StringComparison.Ordinal) && !tableNames.Contains(storedTableName))
                {
                    this.ObsoleteTableNames.Add(storedTableName);
                }
            }

            // TableTypes
            {
                // Object TableType
                var tableType = this.Schema.GetTableType(this.mapping.TableTypeNameForObject);
                if (tableType == null)
                {
                    this.MissingTableTypeNames.Add(this.mapping.TableTypeNameForObject);
                }
                else
                {
                    if (tableType.ColumnByLowercaseColumnName.Count != 1)
                    {
                        this.InvalidTableTypes.Add(tableType);
                    }

                    this.ValidateColumn(tableType, this.mapping.TableTypeColumnNameForObject, SqlTypeForObject);
                }
            }

            this.ValidateTableType(this.mapping.TableTypeNameForCompositeRelation, SqlTypeForObject);
            this.ValidateTableType(this.mapping.TableTypeNameForStringRelation, "nvarchar(max)");
            this.ValidateTableType(this.mapping.TableTypeNameForIntegerRelation, "int");
            this.ValidateTableType(this.mapping.TableTypeNameForFloatRelation, "float");
            this.ValidateTableType(this.mapping.TableTypeNameForDateTimeRelation, "datetime2");
            this.ValidateTableType(this.mapping.TableTypeNameForBooleanRelation, "bit");
            this.ValidateTableType(this.mapping.TableTypeNameForUniqueRelation, "uniqueidentifier");
            this.ValidateTableType(this.mapping.TableTypeNameForBinaryRelation, "varbinary(max)");

            // TODO: Decimal?
            this.ValidateTableType(this.mapping.TableTypeNameForBinaryRelation, "varbinary(max)");

            // Decimal TableType
            foreach (var precisionEntry in this.mapping.TableTypeNameForDecimalRelationByScaleByPrecision)
            {
                foreach (var scaleEntry in precisionEntry.Value)
                {
                    var name = scaleEntry.Value;
                    var precision = precisionEntry.Key;
                    var scale = scaleEntry.Key;

                    this.ValidateTableType(name, $"decimal({precision},{scale})");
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
        // property that Init does not give it, and when the table carries a trigger, a constraint next to its
        // primary key, a unique index or a security policy.
        private void ValidateProperties(SchemaTable table, IEnumerable<(string Name, string SqlType, string Description)> columns, string[] keyColumns, string identityColumn)
        {
            var expected = columns.Select(v => (Name: this.mapping.NormalizeName(v.Name), v.Description)).ToArray();
            var propertiesByColumn = table.ColumnByLowercaseColumnName.ToDictionary(v => v.Key, v => (v.Value.IsNotNull, v.Value.HasDefault, v.Value.IsComputed, v.Value.IsIdentity));
            var lines = CompareColumnProperties(
                expected.Select(v => (v.Name, v.Description)),
                propertiesByColumn,
                keyColumns.Select(this.mapping.NormalizeName).ToArray(),
                identityColumn,
                "computed column");

            foreach (var (name, description) in expected)
            {
                if (table.GetColumn(name) is { IsMasked: true })
                {
                    lines.Add($"{name} is masked and needs no mask: {description}");
                }
            }

            lines.AddRange(table.OtherObjects.Select(v => $"{v.Name} is {v.Kind}: the adapter creates none"));
            this.AddLines(table, lines);
        }

        private void ValidateTableType(string name, string columnType)
        {
            var tableType = this.Schema.GetTableType(name);
            if (tableType == null)
            {
                this.MissingTableTypeNames.Add(name);
            }
            else
            {
                if (tableType.ColumnByLowercaseColumnName.Count != 2)
                {
                    this.InvalidTableTypes.Add(tableType);
                }

                this.ValidateColumn(tableType, this.mapping.TableTypeColumnNameForAssociation, SqlTypeForObject);
                this.ValidateColumn(tableType, this.mapping.TableTypeColumnNameForRole, columnType);
            }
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

        private void ValidateColumn(SchemaTableType tableType, string columnName, string sqlType)
        {
            var objectColumn = tableType.GetColumn(columnName);

            if (objectColumn == null || !objectColumn.SqlType.Equals(sqlType))
            {
                this.InvalidTableTypes.Add(tableType);
            }
        }
    }
}
