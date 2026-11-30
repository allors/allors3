// <copyright file="InitTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
{
    using System;
    using System.Threading;
    using Microsoft.Data.SqlClient;
    using Xunit;
    using C1 = Domain.C1;

    public class InitTest : Sql.InitTest, IClassFixture<Fixture<InitTest>>
    {
        private readonly Profile profile;

        public InitTest() => this.profile = new Profile(this.GetType().Name);

        public override void Dispose() => this.profile.Dispose();

        // Init switches snapshot isolation on in the database of its connection, whatever the name of that
        // database: a name that needs brackets, and a name that holds a quote or a bracket itself.
        [Theory]
        [InlineData("InitTest-Name")]
        [InlineData("InitTest's")]
        [InlineData("InitTest]")]
        public void InitAllowsSnapshotIsolationWhateverTheNameOfTheDatabase(string name)
        {
            // A new database, where snapshot isolation is off.
            Provisioning.DropCreate(name);
            var database = new Profile(name).CreateDatabase();

            // Without snapshot isolation a database object refuses the transaction.
            var exception = Assert.ThrowsAny<Exception>(() => database.CreateTransaction());
            Assert.Contains("Database:\n- ALLOW_SNAPSHOT_ISOLATION needs to be ON: a transaction of the adapter is a snapshot transaction\n", exception.Message);

            database.Init();

            // A transaction of the adapter is a snapshot transaction.
            using (var transaction = database.CreateTransaction())
            {
                C1.Create(transaction);
                transaction.Commit();
            }
        }

        // With read committed snapshot on, a statement that looks at a table neither sees the row that another
        // transaction has not committed nor waits for it. Init looks under a lock on the table: it waits for that
        // transaction, and empties the table once the row is committed.
        [Fact]
        public void InitWaitsForARowThatIsNotCommittedWhenReadCommittedSnapshotIsOn()
        {
            // A database of its own: the option is switched on while nothing else is connected.
            const string Name = "InitTestReadCommittedSnapshot";
            Provisioning.DropCreate(Name);
            var snapshotProfile = new Profile(Name);
            snapshotProfile.ExecuteScalar("ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE");

            var database = (Database)snapshotProfile.CreateDatabase();
            database.Init();
            var c2 = this.Table(this.M.C2);

            Exception exception = null;
            var thread = new Thread(() =>
            {
                try
                {
                    database.Init();
                }
                catch (Exception e)
                {
                    exception = e;
                }
            });

            var started = false;
            try
            {
                using (var connection = new SqlConnection(database.ConnectionString))
                {
                    connection.Open();
                    using (var transaction = connection.BeginTransaction())
                    {
                        using (var command = new SqlCommand($"INSERT INTO {c2} (o) VALUES (1)", connection, transaction))
                        {
                            command.ExecuteNonQuery();
                        }

                        thread.Start();
                        started = true;
                        Assert.False(thread.Join(TimeSpan.FromSeconds(2)), "Init did not wait for the transaction that holds a row in the table.");

                        transaction.Commit();
                    }
                }
            }
            finally
            {
                // The transaction has ended, also when an assertion failed: nothing holds Init any more.
                if (started)
                {
                    thread.Join();
                }
            }

            Assert.Null(exception);
            Assert.Equal(0, snapshotProfile.ExecuteScalar($"SELECT COUNT(*) FROM {c2}"));
        }

        // The adapter owns its tables: what Init did not create on one of them refuses the transaction, until Init
        // has built the schema again.
        [Fact]
        public void InitRebuildsTablesChangedByHand()
        {
            var database = this.CreateDatabase();
            database.Init();

            var objects = this.TableOfObjects;
            var c1 = this.Table(this.M.C1);
            var c2 = this.Table(this.M.C2);
            var c3 = this.Table(this.M.C3);
            var toOne = this.Table(this.M.C1.C1I12many2one);
            var c1String = this.Column(this.M.C1.C1AllorsString);
            var c2String = this.Column(this.M.C2.C2AllorsString);
            var c2Double = this.Column(this.M.C2.C2AllorsDouble);

            try
            {
                // The table of C1 carries a trigger, two constraints, a unique index and a security policy, and
                // one of its role columns is masked.
                this.ExecuteScalar($"CREATE TRIGGER allors.made_by_hand ON {c1} AFTER INSERT AS BEGIN SET NOCOUNT ON; END");
                this.ExecuteScalar($"ALTER TABLE {c1} ADD CONSTRAINT made_by_hand_check CHECK (o > 0)");
                this.ExecuteScalar($"ALTER TABLE {c1} ADD CONSTRAINT made_by_hand_unique UNIQUE ({this.Column(this.M.C1.C1AllorsDouble)})");
                this.ExecuteScalar($"CREATE UNIQUE INDEX made_by_hand_index ON {c1} ({this.Column(this.M.C1.C1AllorsInteger)})");
                this.ExecuteScalar("CREATE FUNCTION allors.made_by_hand_predicate(@o bigint) RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT 1 AS shown");
                this.ExecuteScalar($"CREATE SECURITY POLICY allors.made_by_hand_policy ADD FILTER PREDICATE allors.made_by_hand_predicate(o) ON {c1}");
                this.ExecuteScalar($"ALTER TABLE {c1} ALTER COLUMN {c1String} ADD MASKED WITH (FUNCTION = 'default()')");

                // One role column of the table of C2 does not allow NULL, one has a default and one is computed.
                this.ExecuteScalar($"ALTER TABLE {c2} ALTER COLUMN {c2String} nvarchar(256) NOT NULL");
                this.ExecuteScalar($"ALTER TABLE {c2} ADD CONSTRAINT made_by_hand_default DEFAULT 1 FOR {this.Column(this.M.C2.C2AllorsInteger)}");
                this.ExecuteScalar($"ALTER TABLE {c2} DROP COLUMN {c2Double}");
                this.ExecuteScalar($"ALTER TABLE {c2} ADD {c2Double} AS CAST(1 AS float)");

                // The table of C3 has no primary key.
                var key = this.ExecuteScalar($"SELECT name FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID('{c3}') AND type = 'PK'");
                this.ExecuteScalar($"ALTER TABLE {c3} DROP CONSTRAINT {key}");

                // The objects table numbers its versions, not its objects.
                this.ExecuteScalar($"DROP TABLE {objects}");
                this.ExecuteScalar($"CREATE TABLE {objects} (o bigint NOT NULL PRIMARY KEY, c uniqueidentifier, v bigint IDENTITY(1,1))");

                // The table of a relation type refers to the objects table.
                this.ExecuteScalar($"ALTER TABLE {toOne} ADD CONSTRAINT made_by_hand_reference FOREIGN KEY ({AssociationColumnOfRelationTable(this.M.C1.C1I12many2one)}) REFERENCES {objects} (o)");

                var exception = Assert.ThrowsAny<Exception>(() => this.CreateDatabase().CreateTransaction());
                Assert.Contains($"- {objects}: the objects table\n  - o is not an identity column and needs to be one: the id of the object\n  - v is an identity column and needs to be an ordinary column: the version of the object\n", exception.Message);
                Assert.Contains($"- {c1}: the table of the class C1\n  - {c1String} is masked and needs no mask: the role of the relation type C1.C1AllorsString\n  - made_by_hand is a trigger: the adapter creates none\n  - made_by_hand_check is a check constraint: the adapter creates none\n  - made_by_hand_unique is a unique constraint: the adapter creates none\n  - made_by_hand_index is a unique index: the adapter creates none\n  - made_by_hand_policy is a security policy: the adapter creates none\n", exception.Message);
                Assert.Contains($"- {c2}: the table of the class C2\n", exception.Message);
                Assert.Contains($"  - {c2String} is NOT NULL and needs to allow NULL: the role of the relation type C2.C2AllorsString\n", exception.Message);
                Assert.Contains($"  - {this.Column(this.M.C2.C2AllorsInteger)} has a default and needs none: the role of the relation type C2.C2AllorsInteger\n", exception.Message);
                Assert.Contains($"  - {c2Double} is a computed column and needs to be an ordinary column: the role of the relation type C2.C2AllorsDouble\n", exception.Message);
                Assert.Contains($"- {c3}: the table of the class C3\n  - the primary key is missing and needs to be on (o)\n", exception.Message);
                Assert.Contains($"- {toOne}: the table of the relation type C1.C1I12many2one, ManyToOne\n  - made_by_hand_reference is a foreign key: the adapter creates none\n", exception.Message);

                // SQL Server does not drop a table that a security policy refers to. The policy is no part of the
                // table: Init leaves it to whoever made it, and changes nothing.
                Assert.ThrowsAny<Exception>(() => database.Init());
                Assert.Equal(1, this.ExecuteScalar($"SELECT COUNT(*) FROM sys.triggers WHERE parent_id = OBJECT_ID('{c1}')"));

                // Without the policy Init builds the schema again. It first drops the foreign keys of its tables:
                // the one between two of them holds up neither.
                this.ExecuteScalar("DROP SECURITY POLICY allors.made_by_hand_policy");
                database.Init();
                using (var transaction = database.CreateTransaction())
                {
                    C1.Create(transaction).C1I12many2one = Domain.C2.Create(transaction);
                    transaction.Commit();
                }
            }
            finally
            {
                this.ExecuteScalar("DROP SECURITY POLICY IF EXISTS allors.made_by_hand_policy");
                this.ExecuteScalar("DROP FUNCTION IF EXISTS allors.made_by_hand_predicate");
            }
        }

        // Init builds the schema again after it has dropped the table types whose names start with allors_t_. It
        // leaves a table type of another name, as it leaves a table.
        [Fact]
        public void InitDropsTheTableTypesOfTheAdapterOnly()
        {
            var database = this.CreateDatabase();
            database.Init();

            this.ExecuteScalar("CREATE TYPE allors.allors_t_made_by_hand AS TABLE (o bigint)");
            this.ExecuteScalar("CREATE TYPE allors.made_by_hand AS TABLE (o bigint)");
            try
            {
                this.ExecuteScalar($"DROP TABLE {this.Table(this.M.C1)}");
                database.Init();

                Assert.Equal(0, this.ExecuteScalar("SELECT COUNT(*) FROM sys.table_types WHERE schema_id = SCHEMA_ID('allors') AND name = 'allors_t_made_by_hand'"));
                Assert.Equal(1, this.ExecuteScalar("SELECT COUNT(*) FROM sys.table_types WHERE schema_id = SCHEMA_ID('allors') AND name = 'made_by_hand'"));
            }
            finally
            {
                this.ExecuteScalar("DROP TYPE IF EXISTS allors.allors_t_made_by_hand");
                this.ExecuteScalar("DROP TYPE IF EXISTS allors.made_by_hand");
            }
        }

        protected override IDatabase CreateDatabase() => this.profile.CreateDatabase();

        protected override object ExecuteScalar(string sql) => this.profile.ExecuteScalar(sql);

        // The table types of the adapter.
        protected override int CountOtherObjectsOfTheAdapter() => (int)this.ExecuteScalar("SELECT COUNT(*) FROM sys.table_types WHERE schema_id = SCHEMA_ID('allors') AND name LIKE 'allors[_]t[_]%'");
    }
}
