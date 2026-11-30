// <copyright file="Schema.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using Microsoft.Data.SqlClient;

    public class Schema
    {
        public readonly bool Exists;

        public Schema(Database database)
        {
            var mapping = (Mapping)database.Mapping;

            this.TableByName = new Dictionary<string, SchemaTable>();
            this.TableTypeByName = new Dictionary<string, SchemaTableType>();
            this.StoredTableNames = new HashSet<string>(StringComparer.Ordinal);
            this.StoredTableTypeNames = new HashSet<string>(StringComparer.Ordinal);

            using (var connection = new SqlConnection(database.ConnectionString))
            {
                connection.Open();
                try
                {
                    // Schema
                    var cmdText = @"
SELECT  count(schema_name)
FROM    information_schema.schemata
WHERE   schema_name = @schemaName";
                    using (var command = new SqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@schemaName", SqlDbType.NVarChar).Value = database.SchemaName;
                        var schemaCount = (int)command.ExecuteScalar();
                        this.Exists = schemaCount != 0;
                    }

                    // Read columns and primary keys in one round trip. Separate result sets avoid an
                    // expensive join between the information_schema views and the index catalogue. Three more
                    // result sets follow: the properties of the columns, what a table carries next to its
                    // columns and its primary key, and whether the database allows snapshot isolation. A
                    // foreign key is read with the table that it sits on.
                    cmdText = @"
SELECT T.table_name,
       C.column_name,
       C.data_type,
       C.character_maximum_length,
       C.numeric_precision,
       C.numeric_scale
FROM information_schema.tables AS T
FULL OUTER JOIN information_schema.columns AS C
ON T.table_name = C.table_name
WHERE T.table_type = 'BASE TABLE'
AND T.table_schema = @tableSchema
AND C.table_schema = @tableSchema;

SELECT T.name, C.name, K.key_ordinal, COUNT(*) OVER (PARTITION BY T.object_id) AS key_column_count
FROM sys.tables AS T
JOIN sys.indexes AS I ON I.object_id = T.object_id
JOIN sys.index_columns AS K ON K.object_id = I.object_id AND K.index_id = I.index_id
JOIN sys.columns AS C ON C.object_id = K.object_id AND C.column_id = K.column_id
WHERE T.schema_id = SCHEMA_ID(@tableSchema) AND I.is_primary_key = 1 AND I.is_disabled = 0 AND K.key_ordinal > 0;

SELECT T.name, C.name, C.is_nullable, C.is_identity, C.is_computed,
       CAST(CASE WHEN C.default_object_id <> 0 THEN 1 ELSE 0 END AS bit) AS has_default, C.is_masked
FROM sys.tables AS T
JOIN sys.columns AS C ON C.object_id = T.object_id
WHERE T.schema_id = SCHEMA_ID(@tableSchema);

SELECT T.name AS table_name, O.kind, O.name
FROM sys.tables AS T
CROSS APPLY (
    SELECT 1 AS position, 'a trigger' AS kind, G.name
    FROM sys.triggers AS G
    WHERE G.parent_id = T.object_id
    UNION ALL
    SELECT 2, 'a check constraint', K.name
    FROM sys.check_constraints AS K
    WHERE K.parent_object_id = T.object_id
    UNION ALL
    SELECT 3, 'a unique constraint', K.name
    FROM sys.key_constraints AS K
    WHERE K.parent_object_id = T.object_id AND K.type = 'UQ'
    UNION ALL
    SELECT 4, 'a foreign key', K.name
    FROM sys.foreign_keys AS K
    WHERE K.parent_object_id = T.object_id
    UNION ALL
    SELECT 5, 'a unique index', I.name
    FROM sys.indexes AS I
    WHERE I.object_id = T.object_id AND I.is_unique = 1 AND I.is_primary_key = 0
    AND I.is_unique_constraint = 0 AND I.is_hypothetical = 0
    UNION ALL
    SELECT DISTINCT 6, 'a security policy', P.name
    FROM sys.security_predicates AS S
    JOIN sys.security_policies AS P ON P.object_id = S.object_id
    WHERE S.target_object_id = T.object_id) AS O
WHERE T.schema_id = SCHEMA_ID(@tableSchema)
ORDER BY T.name, O.position, O.name;

SELECT snapshot_isolation_state FROM sys.databases WHERE database_id = DB_ID()";

                    using (var command = new SqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@tableSchema", SqlDbType.NVarChar).Value = database.SchemaName;
                        using (var reader = command.ExecuteReader())
                        {
                            var tableNameOrdinal = reader.GetOrdinal("table_name");
                            var columnNameOrdinal = reader.GetOrdinal("column_name");
                            var dataTypeOrdinal = reader.GetOrdinal("data_type");
                            var characterMaximumLengthOrdinal = reader.GetOrdinal("character_maximum_length");
                            var numericPrecisionOrdinal = reader.GetOrdinal("numeric_precision");
                            var numericScaleOrdinal = reader.GetOrdinal("numeric_scale");

                            while (reader.Read())
                            {
                                var tableName = reader.GetString(tableNameOrdinal);
                                this.StoredTableNames.Add(tableName);
                                var columnName = reader.GetString(columnNameOrdinal);
                                var dataType = reader.GetString(dataTypeOrdinal).Trim().ToLowerInvariant();
                                var characterMaximumLength = reader.IsDBNull(characterMaximumLengthOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(characterMaximumLengthOrdinal));
                                var numericPrecision = reader.IsDBNull(numericPrecisionOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(numericPrecisionOrdinal));
                                var numericScale = reader.IsDBNull(numericScaleOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(numericScaleOrdinal));

                                tableName = tableName.Trim().ToLowerInvariant();
                                tableName = mapping.NormalizeName(tableName);
                                var fullyQualifiedTableName = $"{database.SchemaName}.{tableName}";

                                columnName = mapping.NormalizeName(columnName);

                                if (!this.TableByName.TryGetValue(fullyQualifiedTableName, out var table))
                                {
                                    table = new SchemaTable(this, fullyQualifiedTableName);
                                    this.TableByName[fullyQualifiedTableName] = table;
                                }

                                if (!reader.IsDBNull(columnNameOrdinal))
                                {
                                    var column = new SchemaTableColumn(table, columnName, dataType, characterMaximumLength, numericPrecision, numericScale);
                                    table.ColumnByLowercaseColumnName[column.LowercaseName] = column;
                                }
                            }

                            reader.NextResult();
                            while (reader.Read())
                            {
                                var tableName = mapping.NormalizeName(reader.GetString(0).Trim());
                                var table = this.GetTable($"{database.SchemaName}.{tableName}");
                                if (table != null)
                                {
                                    table.PrimaryKeyColumnCount = reader.GetInt32(3);
                                    var column = table.GetColumn(mapping.NormalizeName(reader.GetString(1)));
                                    if (column != null)
                                    {
                                        column.PrimaryKeyOrdinal = reader.GetByte(2);
                                    }
                                }
                            }

                            reader.NextResult();
                            while (reader.Read())
                            {
                                var tableName = mapping.NormalizeName(reader.GetString(0).Trim());
                                var column = this.GetTable($"{database.SchemaName}.{tableName}")?.GetColumn(mapping.NormalizeName(reader.GetString(1)));
                                if (column != null)
                                {
                                    column.IsNotNull = !reader.IsDBNull(2) && !reader.GetBoolean(2);
                                    column.IsIdentity = reader.GetBoolean(3);
                                    column.IsComputed = reader.GetBoolean(4);
                                    column.HasDefault = reader.GetBoolean(5);
                                    column.IsMasked = reader.GetBoolean(6);
                                }
                            }

                            reader.NextResult();
                            while (reader.Read())
                            {
                                var tableName = mapping.NormalizeName(reader.GetString(0).Trim());
                                this.GetTable($"{database.SchemaName}.{tableName}")?.OtherObjects.Add((reader.GetString(1), reader.GetString(2)));
                            }

                            // 1 is ON. While the option is being switched on or off, no snapshot transaction starts.
                            reader.NextResult();
                            this.AllowsSnapshotIsolation = reader.Read() && Convert.ToInt32(reader.GetValue(0)) == 1;
                        }
                    }

                    // Table Types
                    cmdText = @"
select tt.name as table_name, c.name as column_name, t.name AS data_type, c.max_length, c.precision, c.scale
from sys.table_types tt
inner join sys.columns c on c.object_id = tt.type_table_object_id
INNER JOIN sys.types AS t ON t.user_type_id = c.user_type_id
where tt.schema_id = SCHEMA_ID(@domainSchema)";

                    using (var command = new SqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@domainSchema", SqlDbType.NVarChar).Value = database.SchemaName;
                        using (var reader = command.ExecuteReader())
                        {
                            var tableNameOrdinal = reader.GetOrdinal("table_name");
                            var columnNameOrdinal = reader.GetOrdinal("column_name");
                            var dataTypeOrdinal = reader.GetOrdinal("data_type");
                            var maximumLengthOrdinal = reader.GetOrdinal("max_length");
                            var precisionOrdinal = reader.GetOrdinal("precision");
                            var scaleOrdinal = reader.GetOrdinal("scale");

                            while (reader.Read())
                            {
                                var tableName = reader.GetString(tableNameOrdinal);
                                this.StoredTableTypeNames.Add(tableName);
                                var columnName = reader.GetString(columnNameOrdinal);
                                var dataType = reader.GetString(dataTypeOrdinal).Trim().ToLowerInvariant();
                                var maximumLength = reader.IsDBNull(maximumLengthOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(maximumLengthOrdinal));
                                var precision = reader.IsDBNull(precisionOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(precisionOrdinal));
                                var scale = reader.IsDBNull(scaleOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(scaleOrdinal));

                                tableName = tableName.Trim().ToLowerInvariant();
                                var fullyQualifiedTableName = $"{database.SchemaName}.{tableName}";

                                if (!this.TableTypeByName.TryGetValue(fullyQualifiedTableName, out var tableType))
                                {
                                    tableType = new SchemaTableType(this, fullyQualifiedTableName);
                                    this.TableTypeByName[fullyQualifiedTableName] = tableType;
                                }

                                if (!reader.IsDBNull(columnNameOrdinal))
                                {
                                    var column = new SchemaTableTypeColumn(tableType, columnName, dataType, maximumLength, precision, scale);
                                    tableType.ColumnByLowercaseColumnName[column.Name] = column;
                                }
                            }
                        }
                    }
                }
                finally
                {
                    connection.Close();
                }
            }
        }

        /// <summary>
        /// Whether the database allows snapshot isolation, which a transaction of the adapter uses.
        /// </summary>
        internal bool AllowsSnapshotIsolation { get; }

        public Dictionary<string, SchemaTable> TableByName { get; }

        public Dictionary<string, SchemaTableType> TableTypeByName { get; }

        /// <summary>
        /// The names of the tables as SQL Server stores them, without the schema. TableByName has them in lower case:
        /// a table whose name starts with the prefix of the adapter is one of its tables by the name as it is stored.
        /// </summary>
        public HashSet<string> StoredTableNames { get; }

        /// <summary>
        /// The names of the table types as SQL Server stores them, without the schema.
        /// </summary>
        public HashSet<string> StoredTableTypeNames { get; }

        public SchemaTable GetTable(string tableName)
        {
            this.TableByName.TryGetValue(tableName.ToLowerInvariant(), out var table);
            return table;
        }

        public SchemaTableType GetTableType(string tableTypeName)
        {
            this.TableTypeByName.TryGetValue(tableTypeName, out var tableType);
            return tableType;
        }
    }
}
