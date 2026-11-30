// <copyright file="ValidationTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using Meta;
    using Microsoft.Data.SqlClient;
    using Xunit;
    using C1 = Domain.C1;
    using ObjectFactory = ObjectFactory;

    // The validation reads the tables of a schema with their columns from the catalogue of SQL Server. What it
    // reads is what the views tables and columns of information_schema show.
    public class ValidationTest : IClassFixture<Fixture<ValidationTest>>, IDisposable
    {
        // The same read through the views.
        private const string TablesThroughTheViews = @"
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
AND C.table_schema = @tableSchema";

        // What a schema can hold next to the tables of the adapter.
        private static readonly string[] CreateAwkward =
        {
            "CREATE SCHEMA awkward",
            "CREATE TYPE awkward.a_bigint FROM bigint",
            "CREATE TYPE awkward.a_nvarchar FROM nvarchar(10)",
            "CREATE TYPE awkward.a_decimal FROM decimal(12,3)",

            // The types of the adapter and their neighbours, and a column with an identity, a collation, a
            // default, a computed value, a mask and sparse storage.
            @"CREATE TABLE awkward.plain (
                o bigint IDENTITY(1,1) PRIMARY KEY, c uniqueidentifier, s256 nvarchar(256), smax nvarchar(max),
                s1 nvarchar(1), v varchar(20) COLLATE Latin1_General_BIN, vmax varchar(max), ch char(5), nch nchar(5),
                i int DEFAULT 1, n decimal(19,2), n0 decimal, nu numeric(10,4), f float, f24 float(24), r real,
                b bit, d datetime2, d3 datetime2(3), dz datetimeoffset, dt datetime, sd smalldatetime, da date,
                t time, t2 time(2), bin varbinary(max), bin8 varbinary(8), fb binary(4), sm smallint, ti tinyint,
                m money, smm smallmoney, x xml, sv sql_variant, rv rowversion, sn sysname NULL, h hierarchyid,
                g geography, gm geometry, tx text, ntx ntext, im image, comp AS (i * 2),
                compp AS (i * 2) PERSISTED, masked nvarchar(20) MASKED WITH (FUNCTION = 'default()'),
                sp int SPARSE NULL)",

            // Columns of an alias type.
            "CREATE TABLE awkward.typed (o bigint, ab awkward.a_bigint, an awkward.a_nvarchar, ad awkward.a_decimal)",

            // A column that was dropped.
            "CREATE TABLE awkward.dropped (o bigint, gone int)",
            "ALTER TABLE awkward.dropped DROP COLUMN gone",

            // Tables of another kind, and names in another case, with a space and of a reserved word.
            "CREATE PARTITION FUNCTION awkward_function (bigint) AS RANGE LEFT FOR VALUES (1000)",
            "CREATE PARTITION SCHEME awkward_scheme AS PARTITION awkward_function ALL TO ([PRIMARY])",
            "CREATE TABLE awkward.parted (o bigint, c uniqueidentifier) ON awkward_scheme (o)",
            @"CREATE TABLE awkward.versioned (
                o bigint PRIMARY KEY, valid_from datetime2 GENERATED ALWAYS AS ROW START,
                valid_to datetime2 GENERATED ALWAYS AS ROW END, PERIOD FOR SYSTEM_TIME (valid_from, valid_to))
                WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = awkward.versioned_history))",
            "CREATE TABLE awkward.[MixedCase] ([O] bigint, [c] uniqueidentifier)",
            "CREATE TABLE awkward.[with space] ([a column] bigint)",
            "CREATE TABLE awkward.[select] ([from] bigint)",

            // What has columns and is no table.
            "CREATE VIEW awkward.a_view AS SELECT o, c FROM awkward.plain",
            "CREATE TYPE awkward.a_table_type AS TABLE (o bigint, s nvarchar(5))",
        };

        private readonly Profile profile;

        public ValidationTest() => this.profile = new Profile(this.GetType().Name);

        public void Dispose() => this.profile.Dispose();

        [Fact]
        public void TheTablesOfTheAdapterAreReadAsTheViewsShowThem()
        {
            this.profile.CreateDatabase().Init();

            var schema = Read(Provisioning.ConnectionString(this.GetType().Name), "allors");

            Assert.True(schema.Exists);
            Assert.NotEmpty(schema.TableByName);
        }

        [Fact]
        public void WhatASchemaCanHoldIsReadAsTheViewsShowIt()
        {
            // A database of its own: SQL Server drops a schema only once it is empty.
            const string Name = "ValidationTestAwkward";
            Provisioning.DropCreate(Name);
            var awkward = new Profile(Name);
            foreach (var statement in CreateAwkward)
            {
                awkward.ExecuteScalar(statement);
            }

            // The types that SQL Server has since version 17, which is SQL Server 2025. A vector is stored as a
            // varbinary, and the views show it under its own name.
            var hasNewerTypes = (int)awkward.ExecuteScalar("SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int)") >= 17;
            if (hasNewerTypes)
            {
                awkward.ExecuteScalar("CREATE TABLE awkward.newer (j json, vec vector(3))");
            }

            var schema = Read(Provisioning.ConnectionString(Name), "awkward");

            Assert.Equal(hasNewerTypes ? 10 : 9, schema.TableByName.Count);
            Assert.Equal(46, schema.GetTable("awkward.plain").ColumnByLowercaseColumnName.Count);
            Assert.Single(schema.GetTable("awkward.dropped").ColumnByLowercaseColumnName);
            Assert.NotNull(schema.GetTable("awkward.[select]").GetColumn("[from]"));
        }

        // A login sees a table once it holds a permission on it, also one on a single column: the views do not
        // show a table that the login may not touch.
        [SqlLoginTheory]
        [InlineData("")]
        [InlineData("GRANT SELECT ON awkward.plain TO [ValidationTestLogin]")]
        [InlineData("GRANT SELECT ON awkward.plain (o, s256) TO [ValidationTestLogin]")]
        [InlineData("GRANT SELECT ON SCHEMA::awkward TO [ValidationTestLogin]; DENY SELECT ON awkward.typed TO [ValidationTestLogin]")]
        public void TablesOfALoginWithFewPermissionsAreReadAsTheViewsShowThem(string permissions)
        {
            const string Name = "ValidationTestLogin";
            Provisioning.DropCreate(Name);
            var admin = new Profile(Name);
            try
            {
                foreach (var statement in CreateAwkward)
                {
                    admin.ExecuteScalar(statement);
                }

                Master($"IF SUSER_ID('{Name}') IS NULL CREATE LOGIN [{Name}] WITH PASSWORD = 'validation', CHECK_POLICY = OFF");
                admin.ExecuteScalar($"CREATE USER [{Name}] FOR LOGIN [{Name}]");
                if (permissions.Length > 0)
                {
                    admin.ExecuteScalar(permissions);
                }

                var connectionString = new SqlConnectionStringBuilder(Provisioning.ConnectionString(Name))
                {
                    IntegratedSecurity = false,
                    UserID = Name,
                    Password = "validation",
                    Pooling = false,
                }.ConnectionString;

                var schema = Read(connectionString, "awkward");

                Assert.Equal(permissions.Length > 0, schema.GetTable("awkward.plain") != null);
            }
            finally
            {
                // The database goes first, so that the login can be dropped.
                Provisioning.DropCreate(Name);
                Master($"IF SUSER_ID('{Name}') IS NOT NULL DROP LOGIN [{Name}]");
            }
        }

        private static void Master(string sql)
        {
            using var connection = new SqlConnection(Provisioning.ConnectionString("master"));
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        // The schema as the validation reads it over a connection, once it is what the views show over it.
        private static Schema Read(string connectionString, string schemaName)
        {
            var database = new Database(new DefaultDomainDatabaseServices(), new Sql.Configuration
            {
                ObjectFactory = new ObjectFactory(new MetaBuilder().Build(), typeof(C1)),
                ConnectionString = connectionString,
                SchemaName = schemaName,
            });

            var schema = new Schema(database);

            var read = new List<string>();
            foreach (var table in schema.TableByName.Values)
            {
                foreach (var column in table.ColumnByLowercaseColumnName.Values)
                {
                    read.Add(Line(table.Name, column.Name, column.DataType, column.CharacterMaximumLength, column.NumericPrecision, column.NumericScale));
                }
            }

            var shown = new List<string>();
            using (var connection = new SqlConnection(database.ConnectionString))
            {
                connection.Open();

                using (var command = new SqlCommand(TablesThroughTheViews, connection))
                {
                    command.Parameters.Add("@tableSchema", SqlDbType.NVarChar).Value = schemaName;
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            shown.Add(Line(schemaName + "." + reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetValue(3), reader.GetValue(4), reader.GetValue(5)));
                        }
                    }
                }
            }

            read.Sort(StringComparer.Ordinal);
            shown.Sort(StringComparer.Ordinal);

            Assert.Equal(shown, read);

            return schema;
        }

        private static string Line(string table, string column, string dataType, object characterMaximumLength, object numericPrecision, object numericScale) =>
            string.Join("|", Name(table), Name(column), dataType.Trim().ToLowerInvariant(), characterMaximumLength, numericPrecision, numericScale);

        // The adapter writes a name in lower case, and a reserved word between brackets.
        private static string Name(string name) => name.Replace("[", string.Empty).Replace("]", string.Empty).ToLowerInvariant();
    }
}
