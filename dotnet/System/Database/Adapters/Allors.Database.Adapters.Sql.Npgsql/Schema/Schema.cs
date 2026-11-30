// <copyright file="Schema.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System;
    using System.Collections.Generic;
    using global::Npgsql;

    using NpgsqlTypes;

    public class Schema
    {
        public readonly bool Exists;

        // PostgreSQL distinguishes quoted names by case. Validation and catalogue joins use the stored names,
        // while the public schema lookup also accepts the lower-case name of a quoted table.
        private readonly Dictionary<string, SchemaTable> tableByStoredName = new Dictionary<string, SchemaTable>(StringComparer.Ordinal);

        public Schema(Database database)
        {
            var mapping = (Mapping)database.Mapping;

            this.Database = database;
            this.TableByName = new Dictionary<string, SchemaTable>();
            this.StoredTableNames = new HashSet<string>(StringComparer.Ordinal);

            using (var connection = new NpgsqlConnection(database.ConnectionString))
            {
                connection.Open();
                try
                {
                    // The schema is read from the catalogue of PostgreSQL, under the conditions of the views
                    // schemata, tables and columns of information_schema: what is read is what those views
                    // show. A query that joins the views can take PostgreSQL through the columns of the whole
                    // schema once for every table.

                    // Schema: one that the login owns or may use.
                    var cmdText = @"
SELECT  count(*)
FROM    pg_catalog.pg_namespace n
WHERE   n.nspname = @schemaName
AND     (pg_has_role(n.nspowner, 'USAGE') OR has_schema_privilege(n.oid, 'CREATE, USAGE'))";
                    using (var command = new NpgsqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@schemaName", NpgsqlDbType.Varchar).Value = database.SchemaName;
                        var schemaCount = (long)command.ExecuteScalar();
                        this.Exists = schemaCount != 0;
                    }

                    // Read every visible base table, including one with no visible columns.
                    // In tm are the type of a column and its modifier, and for a column of a domain
                    // those of the type that the domain is made of: such a column shows that type. An array
                    // and a type outside pg_catalog show their kind only. The numbers are the ids of the types
                    // that have a length, a precision or a scale: 1042 char, 1043 varchar, 1560 bit, 1562
                    // varbit, 21 smallint, 23 integer, 20 bigint, 1700 numeric, 700 real, 701 double precision.
                    // The primary key lists its key columns in order. Included columns have no position in it.
                    // A generated column has an expression where another column has its default. A domain can
                    // supply a default or a NOT NULL constraint of its own. An identity column has a sequence of its
                    // own, with the start, the increment and the cycle of its numbers.
                    // The second statement reads what a table carries next to its columns and its primary key: the
                    // triggers that are not of the server, the rules, the other constraints, the unique indexes that
                    // no constraint owns and the policies. A foreign key is read with the table that it sits on.
                    // A write through a partitioned table also runs the row triggers and checks the constraints
                    // and indexes of its partitions, even when a partition is in another schema. The third statement
                    // reads the partitions that are unlogged, and the columns that a partition does not let be NULL
                    // where its table does: the row of a write lands in the partition. The partition tree holds the
                    // table itself as well, which is never unlogged and whose columns match themselves.
                    cmdText = @"
SELECT c.relname AS table_name,
       a.attname AS column_name,
       COALESCE(cardinality(pk.conkey), 0) AS primary_key_column_count,
       COALESCE(pk.condeferrable, false) AS primary_key_deferrable,
       COALESCE(array_position(pk.conkey, a.attnum), 0) AS primary_key_ordinal,
       c.relpersistence = 'u' AS is_unlogged,
       c.relrowsecurity OR c.relforcerowsecurity AS has_row_security,
       COALESCE(a.attnotnull OR t.typnotnull, false) AS is_not_null,
       COALESCE((a.atthasdef OR t.typdefaultbin IS NOT NULL) AND a.attgenerated = '', false) AS has_default,
       COALESCE(a.attgenerated <> '', false) AS is_generated,
       COALESCE(a.attidentity <> '', false) AS is_identity,
       COALESCE(s.seqstart, 1) AS identity_start,
       COALESCE(s.seqincrement, 1) AS identity_increment,
       COALESCE(s.seqcycle, false) AS identity_cycles,
       CASE WHEN t.typtype = 'd' THEN
                CASE WHEN bt.typelem <> 0 AND bt.typlen = -1 THEN 'ARRAY'
                     WHEN nbt.nspname = 'pg_catalog' THEN format_type(t.typbasetype, NULL)
                     ELSE 'USER-DEFINED' END
            ELSE
                CASE WHEN t.typelem <> 0 AND t.typlen = -1 THEN 'ARRAY'
                     WHEN nt.nspname = 'pg_catalog' THEN format_type(a.atttypid, NULL)
                     ELSE 'USER-DEFINED' END
       END AS data_type,
       CASE WHEN tm.typmod = -1 THEN NULL
            WHEN tm.typid IN (1042, 1043) THEN tm.typmod - 4
            WHEN tm.typid IN (1560, 1562) THEN tm.typmod
       END AS character_maximum_length,
       CASE tm.typid
            WHEN 21 THEN 16
            WHEN 23 THEN 32
            WHEN 20 THEN 64
            WHEN 1700 THEN CASE WHEN tm.typmod = -1 THEN NULL ELSE ((tm.typmod - 4) >> 16) & 65535 END
            WHEN 700 THEN 24
            WHEN 701 THEN 53
       END AS numeric_precision,
       CASE WHEN tm.typid IN (21, 23, 20) THEN 0
            WHEN tm.typid = 1700 THEN CASE WHEN tm.typmod = -1 THEN NULL ELSE (tm.typmod - 4) & 65535 END
       END AS numeric_scale
FROM pg_catalog.pg_namespace nc
JOIN pg_catalog.pg_class c ON c.relnamespace = nc.oid
LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid
    AND a.attnum > 0 AND NOT a.attisdropped
    AND (pg_has_role(c.relowner, 'USAGE')
         OR has_column_privilege(c.oid, a.attnum, 'SELECT, INSERT, UPDATE, REFERENCES'))
LEFT JOIN pg_catalog.pg_constraint pk ON pk.conrelid = c.oid AND pk.contype = 'p'
LEFT JOIN (pg_catalog.pg_depend sd JOIN pg_catalog.pg_sequence s ON s.seqrelid = sd.objid)
    ON a.attidentity <> '' AND sd.classid = 'pg_catalog.pg_class'::regclass AND sd.refclassid = 'pg_catalog.pg_class'::regclass
    AND sd.refobjid = c.oid AND sd.refobjsubid = a.attnum AND sd.deptype = 'i'
LEFT JOIN pg_catalog.pg_type t ON t.oid = a.atttypid
LEFT JOIN pg_catalog.pg_namespace nt ON nt.oid = t.typnamespace
LEFT JOIN (pg_catalog.pg_type bt JOIN pg_catalog.pg_namespace nbt ON nbt.oid = bt.typnamespace)
    ON t.typtype = 'd' AND t.typbasetype = bt.oid
CROSS JOIN LATERAL (SELECT CASE WHEN t.typtype = 'd' THEN t.typbasetype ELSE a.atttypid END AS typid,
                           CASE WHEN t.typtype = 'd' THEN t.typtypmod ELSE a.atttypmod END AS typmod) tm
WHERE nc.nspname = @tableSchema
AND c.relkind IN ('r', 'p')
AND nc.oid <> pg_my_temp_schema()
AND NOT pg_is_other_temp_schema(nc.oid)
AND (pg_has_role(c.relowner, 'USAGE')
     OR has_table_privilege(c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
     OR has_any_column_privilege(c.oid, 'SELECT, INSERT, UPDATE, REFERENCES'));

WITH roots AS (
    SELECT c.oid, c.relname, c.relkind
    FROM pg_catalog.pg_namespace nc
    JOIN pg_catalog.pg_class c ON c.relnamespace = nc.oid
    WHERE nc.nspname = @tableSchema
    AND c.relkind IN ('r', 'p')),
t AS (
    SELECT oid, relname, '' AS partition
    FROM roots
    UNION ALL
    SELECT c.oid, roots.relname, format(' on partition %I.%I', n.nspname, c.relname)
    FROM roots
    CROSS JOIN LATERAL pg_catalog.pg_partition_tree(roots.oid) p
    JOIN pg_catalog.pg_class c ON c.oid = p.relid
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE roots.relkind = 'p' AND p.level > 0)
SELECT o.table_name, o.kind || o.partition, o.name
FROM (
    SELECT t.relname AS table_name, t.partition, 1 AS position, 'a trigger' AS kind, g.tgname::text AS name
    FROM pg_catalog.pg_trigger g
    JOIN t ON t.oid = g.tgrelid
    WHERE NOT g.tgisinternal
    AND (t.partition = '' OR ((g.tgtype & 1) <> 0 AND NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_depend d
        WHERE d.classid = 'pg_catalog.pg_trigger'::regclass AND d.objid = g.oid AND d.deptype = 'P')))
    UNION ALL
    SELECT t.relname, t.partition, 2, 'a rule', r.rulename::text
    FROM pg_catalog.pg_rewrite r
    JOIN t ON t.oid = r.ev_class
    WHERE t.partition = ''
    UNION ALL
    SELECT t.relname, t.partition,
           CASE k.contype WHEN 'c' THEN 3 WHEN 'u' THEN 4 WHEN 'x' THEN 5 ELSE 6 END,
           CASE k.contype WHEN 'c' THEN 'a check constraint' WHEN 'u' THEN 'a unique constraint'
                          WHEN 'x' THEN 'an exclusion constraint' ELSE 'a foreign key' END,
           k.conname::text
    FROM pg_catalog.pg_constraint k
    JOIN t ON t.oid = k.conrelid
    WHERE k.contype IN ('c', 'u', 'x', 'f')
    AND (t.partition = '' OR (k.conislocal AND k.conparentid = 0))
    UNION ALL
    SELECT t.relname, t.partition, 3, 'a check constraint on the domain of ' || quote_ident(a.attname), k.conname::text
    FROM pg_catalog.pg_constraint k
    JOIN pg_catalog.pg_attribute a ON a.atttypid = k.contypid AND a.attnum > 0 AND NOT a.attisdropped
    JOIN t ON t.oid = a.attrelid
    WHERE k.contype = 'c' AND t.partition = ''
    UNION ALL
    SELECT t.relname, t.partition, 7, 'a unique index', i.relname::text
    FROM pg_catalog.pg_index x
    JOIN t ON t.oid = x.indrelid
    JOIN pg_catalog.pg_class i ON i.oid = x.indexrelid
    WHERE x.indisunique AND NOT x.indisprimary
    AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_constraint k WHERE k.conrelid = x.indrelid AND k.conindid = x.indexrelid)
    AND (t.partition = '' OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_inherits h WHERE h.inhrelid = x.indexrelid))
    UNION ALL
    SELECT t.relname, t.partition, 8, 'a policy', p.polname::text
    FROM pg_catalog.pg_policy p
    JOIN t ON t.oid = p.polrelid
    WHERE t.partition = '') o
ORDER BY o.table_name, o.partition, o.position, o.name;

WITH partitions AS (
    SELECT c.oid AS root, c.relname, p.relid, format('%I.%I', n.nspname, pc.relname) AS partition, pc.relpersistence
    FROM pg_catalog.pg_namespace nc
    JOIN pg_catalog.pg_class c ON c.relnamespace = nc.oid
    CROSS JOIN LATERAL pg_catalog.pg_partition_tree(c.oid) p
    JOIN pg_catalog.pg_class pc ON pc.oid = p.relid
    JOIN pg_catalog.pg_namespace n ON n.oid = pc.relnamespace
    WHERE nc.nspname = @tableSchema AND c.relkind = 'p')
SELECT q.table_name, q.partition, q.column_name
FROM (
    SELECT partitions.relname AS table_name, partitions.partition, NULL::text AS column_name
    FROM partitions
    WHERE partitions.relpersistence = 'u'
    UNION ALL
    SELECT partitions.relname, partitions.partition, a.attname::text
    FROM partitions
    JOIN pg_catalog.pg_attribute a ON a.attrelid = partitions.relid AND a.attnum > 0 AND NOT a.attisdropped AND a.attnotnull
    JOIN pg_catalog.pg_attribute ra ON ra.attrelid = partitions.root AND ra.attname = a.attname AND NOT ra.attnotnull) q
ORDER BY q.table_name, q.partition, q.column_name NULLS FIRST";

                    using (var command = new NpgsqlCommand(cmdText, connection))
                    {
                        command.Parameters.Add("@tableSchema", NpgsqlDbType.Varchar).Value = database.SchemaName;
                        using (var reader = command.ExecuteReader())
                        {
                            var tableNameOrdinal = reader.GetOrdinal("table_name");
                            var columnNameOrdinal = reader.GetOrdinal("column_name");
                            var primaryKeyColumnCountOrdinal = reader.GetOrdinal("primary_key_column_count");
                            var primaryKeyDeferrableOrdinal = reader.GetOrdinal("primary_key_deferrable");
                            var primaryKeyOrdinal = reader.GetOrdinal("primary_key_ordinal");
                            var isUnloggedOrdinal = reader.GetOrdinal("is_unlogged");
                            var hasRowSecurityOrdinal = reader.GetOrdinal("has_row_security");
                            var isNotNullOrdinal = reader.GetOrdinal("is_not_null");
                            var hasDefaultOrdinal = reader.GetOrdinal("has_default");
                            var isGeneratedOrdinal = reader.GetOrdinal("is_generated");
                            var isIdentityOrdinal = reader.GetOrdinal("is_identity");
                            var identityStartOrdinal = reader.GetOrdinal("identity_start");
                            var identityIncrementOrdinal = reader.GetOrdinal("identity_increment");
                            var identityCyclesOrdinal = reader.GetOrdinal("identity_cycles");
                            var dataTypeOrdinal = reader.GetOrdinal("data_type");
                            var characterMaximumLengthOrdinal = reader.GetOrdinal("character_maximum_length");
                            var numericPrecisionOrdinal = reader.GetOrdinal("numeric_precision");
                            var numericScaleOrdinal = reader.GetOrdinal("numeric_scale");

                            while (reader.Read())
                            {
                                var tableName = reader.GetString(tableNameOrdinal);
                                this.StoredTableNames.Add(tableName);

                                var storedName = database.SchemaName + "." + tableName;

                                if (!this.tableByStoredName.TryGetValue(storedName, out var table))
                                {
                                    var lowercaseName = tableName.Trim().ToLowerInvariant();
                                    var fullyQualifiedTableName = database.SchemaName + "." + mapping.NormalizeName(lowercaseName);
                                    table = new SchemaTable(this, fullyQualifiedTableName)
                                    {
                                        PrimaryKeyColumnCount = reader.GetInt32(primaryKeyColumnCountOrdinal),
                                        PrimaryKeyIsDeferrable = reader.GetBoolean(primaryKeyDeferrableOrdinal),
                                        IsUnlogged = reader.GetBoolean(isUnloggedOrdinal),
                                        HasRowSecurity = reader.GetBoolean(hasRowSecurityOrdinal),
                                    };
                                    this.tableByStoredName.Add(storedName, table);
                                    if (tableName == lowercaseName || !this.TableByName.ContainsKey(fullyQualifiedTableName))
                                    {
                                        this.TableByName[fullyQualifiedTableName] = table;
                                    }
                                }

                                if (!reader.IsDBNull(columnNameOrdinal))
                                {
                                    var columnName = mapping.NormalizeName(reader.GetString(columnNameOrdinal));
                                    var dataType = reader.GetString(dataTypeOrdinal).Trim().ToLowerInvariant();
                                    var characterMaximumLength = reader.IsDBNull(characterMaximumLengthOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(characterMaximumLengthOrdinal));
                                    var numericPrecision = reader.IsDBNull(numericPrecisionOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(numericPrecisionOrdinal));
                                    var numericScale = reader.IsDBNull(numericScaleOrdinal) ? (int?)null : Convert.ToInt32(reader.GetValue(numericScaleOrdinal));
                                    var column = new SchemaTableColumn(table, columnName, dataType, characterMaximumLength, numericPrecision, numericScale)
                                    {
                                        PrimaryKeyOrdinal = reader.GetInt32(primaryKeyOrdinal),
                                        IsNotNull = reader.GetBoolean(isNotNullOrdinal),
                                        HasDefault = reader.GetBoolean(hasDefaultOrdinal),
                                        IsGenerated = reader.GetBoolean(isGeneratedOrdinal),
                                        IsIdentity = reader.GetBoolean(isIdentityOrdinal),
                                        IdentityStart = reader.GetInt64(identityStartOrdinal),
                                        IdentityIncrement = reader.GetInt64(identityIncrementOrdinal),
                                        IdentityCycles = reader.GetBoolean(identityCyclesOrdinal),
                                    };
                                    table.ColumnByLowercaseColumnName[column.LowercaseName] = column;
                                }
                            }

                            reader.NextResult();
                            while (reader.Read())
                            {
                                if (this.tableByStoredName.TryGetValue(database.SchemaName + "." + reader.GetString(0), out var table))
                                {
                                    table.OtherObjects.Add((reader.GetString(1), reader.GetString(2)));
                                }
                            }

                            reader.NextResult();
                            while (reader.Read())
                            {
                                if (this.tableByStoredName.TryGetValue(database.SchemaName + "." + reader.GetString(0), out var table))
                                {
                                    if (reader.IsDBNull(2))
                                    {
                                        table.UnloggedPartitions.Add(reader.GetString(1));
                                    }
                                    else
                                    {
                                        table.NotNullColumnsOfPartitions.Add((reader.GetString(2), reader.GetString(1)));
                                    }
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

        public Database Database { get; }

        public Dictionary<string, SchemaTable> TableByName { get; }

        /// <summary>
        /// The names of the tables as PostgreSQL stores them, without the schema. TableByName has them in lower case:
        /// a table whose name starts with the prefix of the adapter is one of its tables by the name as it is stored.
        /// </summary>
        public HashSet<string> StoredTableNames { get; }

        public SchemaTable GetTable(string tableName)
        {
            this.TableByName.TryGetValue(tableName.ToLowerInvariant(), out var table);
            return table;
        }

        internal SchemaTable GetStoredTable(string tableName)
        {
            this.tableByStoredName.TryGetValue(tableName, out var table);
            return table;
        }
    }
}
