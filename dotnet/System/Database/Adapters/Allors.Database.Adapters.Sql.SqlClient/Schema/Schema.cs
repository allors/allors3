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

                    // Read the tables with their columns, and the primary keys, in one round trip. The columns
                    // come from the catalogue in one pass, each with its type and its properties, and they are
                    // described as the view columns of information_schema describes them: the type on which an
                    // alias type is built, a length in characters, and a precision and a scale for the types that
                    // have one. The numbers are the ids of the types: 34 image, 35 text, 98 sql_variant, 99 ntext,
                    // 165 varbinary, 167 varchar, 173 binary, 175 char, 231 nvarchar, 239 nchar, 240 a CLR type,
                    // 241 xml and 244 json; 48 tinyint, 52 smallint, 56 int, 127 bigint, 59 real, 62 float,
                    // 60 money, 122 smallmoney, 106 decimal and 108 numeric. 255 is the type vector, which is
                    // stored as a varbinary. The columns are joined with a left join, which SQL Server answers
                    // faster than an inner join. Two more result sets follow: what a table carries next to its
                    // columns and its primary key, and whether the database allows snapshot isolation and the
                    // login may view its definitions. A trigger and a constraint are objects whose parent is the
                    // table; a foreign key is read with the table that it sits on. The name of the database is
                    // quoted for the permission: a name can hold a bracket.
                    cmdText = @"
SELECT T.name AS table_name,
       C.name AS column_name,
       CASE WHEN C.user_type_id = C.system_type_id THEN Y.name
            ELSE ISNULL(TYPE_NAME(CASE WHEN C.user_type_id = 255 THEN C.user_type_id ELSE C.system_type_id END), Y.name)
       END AS data_type,
       CASE WHEN C.system_type_id IN (231, 239) AND C.max_length <> -1 THEN C.max_length / 2
            WHEN C.system_type_id IN (165, 167, 173, 175, 231, 239, 240, 241, 244) THEN C.max_length
            WHEN C.system_type_id IN (34, 35) THEN 2147483647
            WHEN C.system_type_id = 99 THEN 1073741823
            WHEN C.system_type_id = 98 THEN 0
       END AS character_maximum_length,
       CASE WHEN C.system_type_id IN (48, 52, 56, 59, 60, 62, 106, 108, 122, 127) THEN C.precision END AS numeric_precision,
       CASE WHEN C.system_type_id IN (48, 52, 56, 60, 106, 108, 122, 127) THEN C.scale END AS numeric_scale,
       C.is_nullable,
       C.is_identity,
       C.is_computed,
       CAST(CASE WHEN C.default_object_id <> 0 THEN 1 ELSE 0 END AS bit) AS has_default,
       C.is_masked
FROM sys.tables AS T
LEFT JOIN sys.columns AS C ON C.object_id = T.object_id
LEFT JOIN sys.types AS Y ON Y.user_type_id = C.user_type_id
WHERE T.schema_id = SCHEMA_ID(@tableSchema);

SELECT T.name, C.name, K.key_ordinal, COUNT(*) OVER (PARTITION BY T.object_id) AS key_column_count
FROM sys.tables AS T
JOIN sys.indexes AS I ON I.object_id = T.object_id
JOIN sys.index_columns AS K ON K.object_id = I.object_id AND K.index_id = I.index_id
JOIN sys.columns AS C ON C.object_id = K.object_id AND C.column_id = K.column_id
WHERE T.schema_id = SCHEMA_ID(@tableSchema) AND I.is_primary_key = 1 AND I.is_disabled = 0 AND K.key_ordinal > 0;

SELECT O.table_name, O.kind, O.name
FROM (
    SELECT T.name AS table_name,
           CASE X.type WHEN 'C' THEN 2 WHEN 'UQ' THEN 3 WHEN 'F' THEN 4 ELSE 1 END AS position,
           CASE X.type WHEN 'C' THEN 'a check constraint' WHEN 'UQ' THEN 'a unique constraint'
                       WHEN 'F' THEN 'a foreign key' ELSE 'a trigger' END AS kind,
           X.name
    FROM sys.objects AS X
    JOIN sys.tables AS T ON T.object_id = X.parent_object_id
    WHERE T.schema_id = SCHEMA_ID(@tableSchema) AND X.type IN ('TR', 'TA', 'C', 'UQ', 'F')
    UNION ALL
    SELECT T.name, 5, 'a unique index', I.name
    FROM sys.indexes AS I
    JOIN sys.tables AS T ON T.object_id = I.object_id
    WHERE T.schema_id = SCHEMA_ID(@tableSchema) AND I.is_unique = 1 AND I.is_primary_key = 0
    AND I.is_unique_constraint = 0 AND I.is_hypothetical = 0
    UNION ALL
    SELECT DISTINCT T.name, 6, 'a security policy', P.name
    FROM sys.security_predicates AS S
    JOIN sys.security_policies AS P ON P.object_id = S.object_id
    JOIN sys.tables AS T ON T.object_id = S.target_object_id
    WHERE T.schema_id = SCHEMA_ID(@tableSchema)) AS O
ORDER BY O.table_name, O.position, O.name;

DECLARE @objects nvarchar(517) = QUOTENAME(@tableSchema) + N'.' + QUOTENAME(@objectsTable);
SELECT snapshot_isolation_state,
       CASE WHEN ISNULL(HAS_PERMS_BY_NAME(QUOTENAME(DB_NAME()), 'DATABASE', 'VIEW DEFINITION'), 0) = 0 THEN 0
            -- The owner of the database and the members of db_owner see every policy despite a denial.
            WHEN IS_MEMBER('db_owner') = 1 THEN 1
            -- SQL Server 2022 introduced VIEW SECURITY DEFINITION for reading permissions.
            WHEN HAS_PERMS_BY_NAME(QUOTENAME(DB_NAME()), 'DATABASE', 'VIEW SECURITY DEFINITION') = 0 THEN 0
            WHEN EXISTS (
                SELECT 1 FROM sys.database_permissions AS P
                JOIN sys.user_token AS U ON U.principal_id = P.grantee_principal_id
                WHERE U.usage <> 'AUTHENTICATOR' AND P.state = 'D' AND P.class IN (1, 3)
                AND P.permission_name IN ('CONTROL', 'VIEW DEFINITION', 'VIEW SECURITY DEFINITION')) THEN 0
            ELSE 1 END AS may_view_definitions,
       CASE WHEN IDENT_SEED(@objects) = 1 AND IDENT_INCR(@objects) = 1 THEN 1 ELSE 0 END AS has_object_identity_settings
FROM sys.databases
WHERE database_id = DB_ID()";

                    using (var command = new SqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@tableSchema", SqlDbType.NVarChar).Value = database.SchemaName;
                        command.Parameters.Add("@objectsTable", SqlDbType.NVarChar).Value = Sql.Mapping.ObjectsTableName;
                        using (var reader = command.ExecuteReader())
                        {
                            var tableNameOrdinal = reader.GetOrdinal("table_name");
                            var columnNameOrdinal = reader.GetOrdinal("column_name");
                            var dataTypeOrdinal = reader.GetOrdinal("data_type");
                            var characterMaximumLengthOrdinal = reader.GetOrdinal("character_maximum_length");
                            var numericPrecisionOrdinal = reader.GetOrdinal("numeric_precision");
                            var numericScaleOrdinal = reader.GetOrdinal("numeric_scale");
                            var isNullableOrdinal = reader.GetOrdinal("is_nullable");
                            var isIdentityOrdinal = reader.GetOrdinal("is_identity");
                            var isComputedOrdinal = reader.GetOrdinal("is_computed");
                            var hasDefaultOrdinal = reader.GetOrdinal("has_default");
                            var isMaskedOrdinal = reader.GetOrdinal("is_masked");

                            while (reader.Read())
                            {
                                // A table of which the login sees no column: the views do not show it either.
                                if (reader.IsDBNull(columnNameOrdinal))
                                {
                                    continue;
                                }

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

                                var column = new SchemaTableColumn(table, columnName, dataType, characterMaximumLength, numericPrecision, numericScale)
                                {
                                    IsNotNull = !reader.IsDBNull(isNullableOrdinal) && !reader.GetBoolean(isNullableOrdinal),
                                    IsIdentity = reader.GetBoolean(isIdentityOrdinal),
                                    IsComputed = reader.GetBoolean(isComputedOrdinal),
                                    HasDefault = reader.GetBoolean(hasDefaultOrdinal),
                                    IsMasked = reader.GetBoolean(isMaskedOrdinal),
                                };
                                table.ColumnByLowercaseColumnName[column.LowercaseName] = column;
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
                                this.GetTable($"{database.SchemaName}.{tableName}")?.OtherObjects.Add((reader.GetString(1), reader.GetString(2)));
                            }

                            // 1 is ON. While the option is being switched on or off, no snapshot transaction starts.
                            reader.NextResult();
                            if (reader.Read())
                            {
                                this.AllowsSnapshotIsolation = Convert.ToInt32(reader.GetValue(0)) == 1;
                                this.MayViewDefinitions = reader.GetInt32(1) == 1;
                                this.HasObjectIdentitySettings = reader.GetInt32(2) == 1;
                            }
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

        /// <summary>
        /// Whether the database grant lets the login see all policies. A narrower denial for the user or a
        /// group or role can hide a policy, also from a login that may alter every policy. The owner of the database
        /// and the members of db_owner see every policy despite a denial.
        /// </summary>
        internal bool MayViewDefinitions { get; }

        /// <summary>
        /// Whether the objects table's identity starts at one and increments by one.
        /// </summary>
        internal bool HasObjectIdentitySettings { get; }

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
