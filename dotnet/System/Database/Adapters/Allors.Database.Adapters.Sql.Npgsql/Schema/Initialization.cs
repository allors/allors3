// <copyright file="Initialization.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using global::Npgsql;
    using NpgsqlTypes;

    public class Initialization
    {
        private readonly Database database;
        private readonly Mapping mapping;

        private Validation validation;

        internal Initialization(Database database)
        {
            this.database = database;
            this.mapping = (Mapping)database.Mapping;
        }

        internal bool Execute(bool ensureIndexes)
        {
            this.validation = new Validation(this.database);

            if (this.validation.IsValid)
            {
                this.TruncateTables(ensureIndexes);
            }
            else
            {
                try
                {
                    this.CreateSchema();

                    this.BuildTables(ensureIndexes);
                }
                finally
                {
                    // A rebuild can change the result types of prepared statements. The pool is also cleared when
                    // the rebuild fails: a commit whose answer was lost may have changed the schema.
                    using (var connection = new NpgsqlConnection(this.database.ConnectionString))
                    {
                        NpgsqlConnection.ClearPool(connection);
                    }
                }
            }

            return !this.validation.IsValid;
        }

        private void CreateSchema()
        {
            if (!this.validation.Schema.Exists)
            {
                // CREATE SCHEMA must be in its own batch
                using (var connection = new NpgsqlConnection(this.database.ConnectionString))
                {
                    connection.Open();
                    try
                    {
                        var cmdText = @"
CREATE SCHEMA " + this.database.SchemaName;
                        using (var command = new NpgsqlCommand(cmdText, connection))
                        {
                            command.ExecuteNonQuery();
                        }
                    }
                    finally
                    {
                        connection.Close();
                    }
                }
            }
        }

        // Empties the tables in one transaction: when it fails, it has changed nothing. A truncate gives a
        // table a new file, also when the table is empty, so only the tables that may hold data are truncated.
        private void TruncateTables(bool ensureIndexes)
        {
            // The tables that are not known to be empty. The size of its file says that a table holds no row
            // only for a table of the heap access method without children: the rows of a partitioned table
            // and of a table with a child are in the files of other tables, and another access method keeps
            // its rows where it chooses.
            const string MayHoldData = @"
SELECT t.name
FROM unnest(@names) AS t(name)
WHERE NOT EXISTS (
    SELECT 1
    FROM pg_class c
    WHERE c.oid = t.name::regclass
    AND NOT c.relhassubclass
    AND c.relam = (SELECT oid FROM pg_am WHERE amname = 'heap')
    AND pg_relation_size(c.oid) = 0)";

            var tableNames = new List<string> { this.mapping.TableNameForObjects };

            foreach (var @class in this.mapping.Database.MetaPopulation.DatabaseClasses)
            {
                tableNames.Add(this.mapping.TableNameForObjectByClass[@class]);
            }

            foreach (var relationType in this.mapping.Database.MetaPopulation.DatabaseRelationTypes)
            {
                var associationType = relationType.AssociationType;
                var roleType = relationType.RoleType;

                if (!roleType.ObjectType.IsUnit && ((associationType.IsMany && roleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses))
                {
                    tableNames.Add(this.mapping.TableNameForRelationByRelationType[relationType]);
                }
            }

            using (var connection = new NpgsqlConnection(this.database.ConnectionString))
            {
                connection.Open();
                try
                {
                    var indexes = ensureIndexes ? new Indexes(this.database) : null;
                    SchemaIndex[] leftovers;
                    using (var transaction = connection.BeginTransaction())
                    {
                        // Every table is locked before the look at its size: no other transaction then holds a
                        // row in it that is not committed, or writes to it before the truncate.
                        var lockText = "LOCK TABLE " + string.Join(", ", tableNames) + " IN ACCESS EXCLUSIVE MODE";
                        using (var command = new NpgsqlCommand(lockText, connection, transaction))
                        {
                            indexes?.Lock(connection, transaction, commandTimeout: command.CommandTimeout);
                            command.ExecuteNonQuery();
                        }

                        // The objects table numbers the objects. It is truncated whatever it holds: the numbering
                        // starts again, as it does when the table is created.
                        var truncate = new List<string> { this.mapping.TableNameForObjects };

                        using (var command = new NpgsqlCommand(MayHoldData, connection, transaction))
                        {
                            command.Parameters.Add("@names", NpgsqlDbType.Array | NpgsqlDbType.Text).Value = tableNames.GetRange(1, tableNames.Count - 1).ToArray();
                            using (var reader = command.ExecuteReader())
                            {
                                while (reader.Read())
                                {
                                    truncate.Add(reader.GetString(0));
                                }
                            }
                        }

                        var truncateText = "TRUNCATE TABLE " + string.Join(", ", truncate) + " RESTART IDENTITY";
                        using (var command = new NpgsqlCommand(truncateText, connection, transaction))
                        {
                            command.ExecuteNonQuery();
                        }

                        leftovers = indexes?.CreateMissing(connection, transaction);
                        transaction.Commit();
                    }

                    if (leftovers is { Length: > 0 })
                    {
                        indexes.Drop(connection, leftovers);
                    }
                }
                finally
                {
                    connection.Close();
                }
            }
        }

        // Init builds its required indexes in the transaction that replaces the tables. A load builds
        // them once the tables hold its rows. The transaction holds a lock on every table, index and sequence
        // that it drops and creates until it commits. When the lock table of the server cannot hold them,
        // PostgreSQL answers out of shared memory, and names the setting to raise in a hint that its message
        // lacks: the message of Init has both.
        private void BuildTables(bool ensureIndexes)
        {
            using (var connection = new NpgsqlConnection(this.database.ConnectionString))
            {
                connection.Open();
                try
                {
                    using (var transaction = connection.BeginTransaction())
                    {
                        var indexes = ensureIndexes ? new Indexes(this.database) : null;
                        indexes?.Lock(connection, transaction, commandTimeout: connection.CommandTimeout);
                        this.DropTables(connection, transaction);
                        this.CreateTables(connection, transaction);
                        indexes?.CreateMissing(connection, transaction);
                        transaction.Commit();
                    }
                }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.OutOfMemory)
                {
                    var hint = string.IsNullOrEmpty(e.Hint) ? string.Empty : e.Hint + " ";
                    throw new Exception($"Init could not build the schema again: {e.Message}. {hint}The transaction that drops and creates the tables holds a lock on every table, index and sequence until it commits. Nothing was changed.", e);
                }
                finally
                {
                    connection.Close();
                }
            }
        }

        // Drops every table of the adapter: each table whose name starts with the prefix, as PostgreSQL stores the
        // name, those of the model and those of an earlier model that this one lacks. The other tables stay. One
        // statement drops them all: a foreign key between two of them, and a partition whose parent goes with it,
        // hold up neither.
        private void DropTables(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            var tableNames = this.validation.Schema.StoredTableNames
                .Where(v => v.StartsWith(Sql.Mapping.Prefix, StringComparison.Ordinal))
                .Select(v => this.database.SchemaName + ".\"" + v.Replace("\"", "\"\"") + "\"")
                .ToArray();

            if (tableNames.Length > 0)
            {
                using (var command = new NpgsqlCommand("DROP TABLE IF EXISTS " + string.Join(", ", tableNames), connection, transaction))
                {
                    command.ExecuteNonQuery();
                }
            }
        }

        private void CreateTables(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            {
                var sql = new StringBuilder();
                sql.Append("CREATE TABLE " + this.mapping.TableNameForObjects + "\n");
                sql.Append("(\n");
                sql.Append(Mapping.ColumnNameForObject + " BIGINT GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,\n");
                sql.Append(Mapping.ColumnNameForClass + " " + Mapping.SqlTypeForClass + ",\n");
                sql.Append(Mapping.ColumnNameForVersion + " " + Mapping.SqlTypeForVersion + "\n");
                sql.Append(")\n");

                using (var command = new NpgsqlCommand(sql.ToString(), connection, transaction))
                {
                    command.ExecuteNonQuery();
                }
            }

            foreach (var @class in this.mapping.Database.MetaPopulation.DatabaseClasses)
            {
                var tableName = this.mapping.TableNameForObjectByClass[@class];

                var sql = new StringBuilder();
                sql.Append("CREATE TABLE " + tableName + "\n");
                sql.Append("(\n");
                sql.Append(Mapping.ColumnNameForObject + " " + Mapping.SqlTypeForObject + " PRIMARY KEY,\n");
                sql.Append(Mapping.ColumnNameForClass + " " + Mapping.SqlTypeForClass);

                foreach (var associationType in @class.DatabaseAssociationTypes)
                {
                    var relationType = associationType.RelationType;
                    var roleType = relationType.RoleType;
                    if (!(associationType.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses && roleType.IsMany)
                    {
                        sql.Append(",\n" + this.mapping.ColumnNameByRelationType[relationType] + " " + Mapping.SqlTypeForObject);
                    }
                }

                foreach (var roleType in @class.DatabaseRoleTypes)
                {
                    var relationType = roleType.RelationType;
                    var associationType3 = relationType.AssociationType;
                    if (roleType.ObjectType.IsUnit)
                    {
                        sql.Append(",\n" + this.mapping.ColumnNameByRelationType[relationType] + " " + this.mapping.GetSqlType(roleType));
                    }
                    else if (!(associationType3.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses && !roleType.IsMany)
                    {
                        sql.Append(",\n" + this.mapping.ColumnNameByRelationType[relationType] + " " + Mapping.SqlTypeForObject);
                    }
                }

                sql.Append(")\n");

                using (var command = new NpgsqlCommand(sql.ToString(), connection, transaction))
                {
                    command.ExecuteNonQuery();
                }
            }

            foreach (var relationType in this.mapping.Database.MetaPopulation.DatabaseRelationTypes)
            {
                var associationType = relationType.AssociationType;
                var roleType = relationType.RoleType;

                if (!roleType.ObjectType.IsUnit && ((associationType.IsMany && roleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses))
                {
                    var tableName = this.mapping.TableNameForRelationByRelationType[relationType];
                    var association = Mapping.RelationTableAssociationColumnNameFor(relationType);
                    var role = Mapping.RelationTableRoleColumnNameFor(relationType);

                    var sql =
$@"CREATE TABLE {tableName}(
    {association} {Mapping.SqlTypeForObject},
    {role} {Mapping.SqlTypeForObject},
    {(relationType.RoleType.IsOne
          ? $"PRIMARY KEY ({association})\n"
          : $"PRIMARY KEY ({association}, {role})\n")}

)";

                    using (var command = new NpgsqlCommand(sql, connection, transaction))
                    {
                        command.ExecuteNonQuery();
                    }
                }
            }
        }

    }
}
