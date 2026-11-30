// <copyright file="Initialization.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Text;
    using Microsoft.Data.SqlClient;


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

        private string ConnectionString
        {
            get
            {
                var builder = new SqlConnectionStringBuilder(this.database.ConnectionString) { Pooling = false };
                return builder.ConnectionString;
            }
        }

        internal bool Execute(bool ensureIndexes)
        {
            // The validation reads before snapshot isolation is allowed. SQL Server made the statement that allows
            // it wait about four seconds, with the wait type ENABLE_VERSIONING, in most runs where it came on the
            // first connection opened to a new database, and not once another connection had queried the database.
            // By then the validation has queried it, on a connection of its own.
            this.validation = new Validation(this.database);
            if (!this.validation.Schema.MayViewDefinitions)
            {
                throw new InvalidOperationException(this.validation.Message);
            }

            this.AllowSnapshotIsolation();

            // Snapshot isolation is allowed by now, whatever the validation read of it: Init decides on the tables
            // and the table types alone. It empties a schema that is valid apart from the option, and does not
            // build it again.
            if (this.validation.HasValidSchema)
            {
                this.TruncateTables(ensureIndexes);
                return false;
            }

            this.CreateSchema();

            this.BuildTablesAndTableTypes();
            return true;
        }

        private void AllowSnapshotIsolation()
        {
            using var connection = new SqlConnection(this.ConnectionString);
            connection.Open();
            try
            {
                // Asked first, and altered only when snapshot isolation is off: SQL Server refuses the statement
                // below to a login that may not alter the database, also when it has nothing to alter.
                using (var ask = new SqlCommand("SELECT snapshot_isolation_state FROM sys.databases WHERE database_id = DB_ID()", connection))
                {
                    if (ask.ExecuteScalar() is byte state && state != 0)
                    {
                        return;
                    }
                }

                // The database of the connection, without its name: a name can need brackets, and can hold a
                // quote or a bracket itself.
                using var command = new SqlCommand("ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION ON", connection);
                command.ExecuteNonQuery();
            }
            finally
            {
                connection.Close();
            }
        }

        private void CreateSchema()
        {
            if (!this.validation.Schema.Exists)
            {
                // CREATE SCHEMA must be in its own batch
                using var connection = new SqlConnection(this.ConnectionString);
                connection.Open();
                try
                {
                    var cmdText = $@"
CREATE SCHEMA {this.database.SchemaName}";
                    using var command = new SqlCommand(cmdText, connection);
                    command.ExecuteNonQuery();
                }
                finally
                {
                    connection.Close();
                }
            }
        }

        // Drops and creates the table types and the tables in one transaction: when it fails, it has changed
        // nothing. The table types go first: SQL Server does not drop a table type that another object of the
        // schema uses, and Init then stops at that table type.
        private void BuildTablesAndTableTypes()
        {
            using var connection = new SqlConnection(this.ConnectionString);
            connection.Open();
            try
            {
                using var transaction = connection.BeginTransaction();
                this.DropTableTypes(connection, transaction);
                this.DropForeignKeys(connection, transaction);
                this.DropTables(connection, transaction);
                this.CreateTables(connection, transaction);
                this.CreateTableTypes(connection, transaction);
                transaction.Commit();
            }
            finally
            {
                connection.Close();
            }
        }

        // Drops the table types of the adapter: each table type whose name starts with the prefix of its table types,
        // as SQL Server stores the name. The other table types of the schema stay.
        private void DropTableTypes(SqlConnection connection, SqlTransaction transaction)
        {
            foreach (var name in this.validation.Schema.StoredTableTypeNames)
            {
                if (name.StartsWith(Mapping.TableTypePrefix, StringComparison.Ordinal))
                {
                    using var command = new SqlCommand($"DROP TYPE {this.Quote(name)}", connection, transaction);
                    command.ExecuteNonQuery();
                }
            }
        }

        private void CreateTableTypes(SqlConnection connection, SqlTransaction transaction)
        {
            foreach (var dictionaryEntry in this.mapping.TableTypeDefinitionByName)
            {
                var definition = dictionaryEntry.Value;

                using var command = new SqlCommand(definition, connection, transaction);
                command.ExecuteNonQuery();
            }
        }

        // Empties the tables in one transaction: when it fails, it has changed nothing. Only the tables that
        // hold a row are truncated.
        private void TruncateTables(bool ensureIndexes)
        {
            var sql = new StringBuilder();

            // The objects table numbers the objects. It is truncated whatever it holds: the numbering starts
            // again, as it does when the table is created.
            sql.Append("TRUNCATE TABLE " + this.mapping.TableNameForObjects + ";\n");

            foreach (var @class in this.mapping.Database.MetaPopulation.DatabaseClasses)
            {
                var tableName = this.mapping.TableNameForObjectByClass[@class];

                AppendTruncateTable(sql, tableName);
            }

            foreach (var relationType in this.mapping.Database.MetaPopulation.DatabaseRelationTypes)
            {
                var associationType = relationType.AssociationType;
                var roleType = relationType.RoleType;

                if (!roleType.ObjectType.IsUnit && ((associationType.IsMany && roleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses))
                {
                    var tableName = this.mapping.TableNameForRelationByRelationType[relationType];
                    AppendTruncateTable(sql, tableName);
                }
            }

            using var connection = new SqlConnection(this.ConnectionString);
            connection.Open();
            try
            {
                // One batch. The transaction is committed here, once the batch has ended without an error:
                // after an error that ends its statement only, SQL Server goes on with the rest of a batch.
                using var transaction = connection.BeginTransaction();
                // Index maintenance also takes the schema lock before it locks a table.
                var indexes = ensureIndexes ? new Indexes(this.database) : null;
                using var command = new SqlCommand(sql.ToString(), connection, transaction);
                indexes?.Lock(connection, transaction, commandTimeout: command.CommandTimeout);
                command.ExecuteNonQuery();
                var leftovers = indexes?.CreateMissing(connection, transaction);
                transaction.Commit();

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

        // Drops the foreign keys that sit on the tables of the adapter. SQL Server does not drop a table that a
        // foreign key refers to, also when the table of that foreign key is dropped in the same transaction: one
        // between two tables of the adapter would hold up Init. A foreign key on another table stays.
        private void DropForeignKeys(SqlConnection connection, SqlTransaction transaction)
        {
            var foreignKeys = new List<(string Table, string Name)>();
            using (var command = new SqlCommand("SELECT T.name, K.name FROM sys.foreign_keys AS K JOIN sys.tables AS T ON T.object_id = K.parent_object_id WHERE T.schema_id = SCHEMA_ID(@tableSchema)", connection, transaction))
            {
                command.Parameters.Add("@tableSchema", SqlDbType.NVarChar).Value = this.database.SchemaName;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    foreignKeys.Add((reader.GetString(0), reader.GetString(1)));
                }
            }

            foreach (var (table, name) in foreignKeys)
            {
                if (table.StartsWith(Sql.Mapping.Prefix, StringComparison.Ordinal))
                {
                    using var command = new SqlCommand($"ALTER TABLE {this.Quote(table)} DROP CONSTRAINT [{name.Replace("]", "]]")}]", connection, transaction);
                    command.ExecuteNonQuery();
                }
            }
        }

        // Drops every table of the adapter: each table whose name starts with the prefix, as SQL Server stores the
        // name, those of the model and those of an earlier model that this one lacks. The other tables stay.
        private void DropTables(SqlConnection connection, SqlTransaction transaction)
        {
            foreach (var name in this.validation.Schema.StoredTableNames)
            {
                if (name.StartsWith(Sql.Mapping.Prefix, StringComparison.Ordinal))
                {
                    using var command = new SqlCommand($"DROP TABLE {this.Quote(name)}", connection, transaction);
                    command.ExecuteNonQuery();
                }
            }
        }

        private void CreateTables(SqlConnection connection, SqlTransaction transaction)
        {
            {
                var sql = new StringBuilder();
                sql.Append($"CREATE TABLE {this.mapping.TableNameForObjects}\n");
                sql.Append("(\n");
                sql.Append($"{Sql.Mapping.ColumnNameForObject} {Mapping.SqlTypeForObject} IDENTITY(1,1) PRIMARY KEY,\n");
                sql.Append($"{Sql.Mapping.ColumnNameForClass} {Mapping.SqlTypeForClass},\n");
                sql.Append($"{Sql.Mapping.ColumnNameForVersion} {Mapping.SqlTypeForVersion}\n");
                sql.Append(")\n");

                using var command = new SqlCommand(sql.ToString(), connection, transaction);
                command.ExecuteNonQuery();
            }

            foreach (var @class in this.mapping.Database.MetaPopulation.DatabaseClasses)
            {
                var tableName = this.mapping.TableNameForObjectByClass[@class];

                var sql = new StringBuilder();
                sql.Append($"CREATE TABLE {tableName}\n");
                sql.Append("(\n");
                sql.Append($"{Sql.Mapping.ColumnNameForObject} {Mapping.SqlTypeForObject} PRIMARY KEY,\n");
                sql.Append($"{Sql.Mapping.ColumnNameForClass} {Mapping.SqlTypeForClass}");

                foreach (var associationType in @class.DatabaseAssociationTypes)
                {
                    var relationType = associationType.RelationType;
                    var roleType = relationType.RoleType;
                    if (!(associationType.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses && roleType.IsMany)
                    {
                        sql.Append(
                            $",\n{this.mapping.ColumnNameByRelationType[relationType]} {Mapping.SqlTypeForObject}");
                    }
                }

                foreach (var roleType in @class.DatabaseRoleTypes)
                {
                    var relationType = roleType.RelationType;
                    var associationType3 = relationType.AssociationType;
                    if (roleType.ObjectType.IsUnit)
                    {
                        sql.Append(
                            $",\n{this.mapping.ColumnNameByRelationType[relationType]} {this.mapping.GetSqlType(roleType)}");
                    }
                    else if (!(associationType3.IsMany && roleType.IsMany) && relationType.ExistExclusiveDatabaseClasses && !roleType.IsMany)
                    {
                        sql.Append(
                            $",\n{this.mapping.ColumnNameByRelationType[relationType]} {Mapping.SqlTypeForObject}");
                    }
                }

                sql.Append(")\n");

                using var command = new SqlCommand(sql.ToString(), connection, transaction);
                command.ExecuteNonQuery();
            }

            foreach (var relationType in this.mapping.Database.MetaPopulation.DatabaseRelationTypes)
            {
                var associationType = relationType.AssociationType;
                var roleType = relationType.RoleType;

                if (!roleType.ObjectType.IsUnit && ((associationType.IsMany && roleType.IsMany) || !relationType.ExistExclusiveDatabaseClasses))
                {
                    var tableName = this.mapping.TableNameForRelationByRelationType[relationType];
                    var association = Sql.Mapping.RelationTableAssociationColumnNameFor(relationType);
                    var role = Sql.Mapping.RelationTableRoleColumnNameFor(relationType);

                    var sql =
                        $@"CREATE TABLE {tableName}(
    {association} {Mapping.SqlTypeForObject},
    {role} {Mapping.SqlTypeForObject},
    {(relationType.RoleType.IsOne
                                ? $"PRIMARY KEY ({association})\n"
                                : $"PRIMARY KEY ({association}, {role})\n")}

)";

                    using var command = new SqlCommand(sql, connection, transaction);
                    command.ExecuteNonQuery();
                }
            }
        }

        // The look takes an exclusive lock on the table, which it keeps until the transaction ends: it waits for
        // a transaction that holds a row in the table that is not committed, and no other transaction writes
        // to the table before the truncate. Without the lock, and with read committed snapshot on, the look
        // does not see such a row and does not wait for it.
        private static void AppendTruncateTable(StringBuilder sql, string tableName) =>
            sql.Append("IF EXISTS (SELECT * FROM " + tableName + " WITH (TABLOCKX)) TRUNCATE TABLE " + tableName + ";\n");

        // The name of an object of the schema as SQL Server stores it, in brackets.
        private string Quote(string name) => $"[{this.database.SchemaName.Replace("]", "]]")}].[{name.Replace("]", "]]")}]";
    }
}
