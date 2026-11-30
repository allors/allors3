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
    using ObjectFactory = ObjectFactory;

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

        // The validation sees a security policy only when the login may view the definitions of the database, as
        // the owner of the database may. A login with rights on the data alone sees none, also when it may view the
        // definitions of the schema: a policy can be in another schema than its table. Without the permission a
        // database object refuses the transaction. A denial hides a policy also from a login that may alter every
        // policy; a member of db_owner sees the policy despite one.
        [SqlLoginTheory]
        [InlineData("", false)]
        [InlineData("GRANT VIEW DEFINITION ON SCHEMA::allors TO [InitTestLogin]", false)]
        [InlineData("GRANT VIEW DEFINITION TO [InitTestLogin]; CREATE ROLE limited_definitions; ALTER ROLE limited_definitions ADD MEMBER [InitTestLogin]; DENY VIEW DEFINITION ON SCHEMA::dbo TO limited_definitions", false)]
        [InlineData("GRANT VIEW DEFINITION, ALTER ANY SECURITY POLICY TO [InitTestLogin]; CREATE ROLE limited_definitions; ALTER ROLE limited_definitions ADD MEMBER [InitTestLogin]; DENY VIEW DEFINITION ON SCHEMA::dbo TO limited_definitions", false)]
        [InlineData("GRANT VIEW DEFINITION TO [InitTestLogin]", true)]
        [InlineData("ALTER ROLE db_owner ADD MEMBER [InitTestLogin]", true)]
        [InlineData("ALTER ROLE db_owner ADD MEMBER [InitTestLogin]; CREATE ROLE limited_definitions; ALTER ROLE limited_definitions ADD MEMBER [InitTestLogin]; DENY VIEW DEFINITION ON SCHEMA::dbo TO limited_definitions", true)]
        public void ALoginThatMayNotViewTheDefinitionsOfTheDatabaseIsRefused(string permission, bool opens)
        {
            const string Name = "InitTestLogin";
            Provisioning.DropCreate(Name);
            var admin = new Profile(Name);
            var login = Name + "_" + Guid.NewGuid().ToString("N");
            var master = new Profile("master");
            master.ExecuteScalar($"CREATE LOGIN [{login}] WITH PASSWORD = 'validation', CHECK_POLICY = OFF");
            try
            {
                var adminDatabase = admin.CreateDatabase();
                adminDatabase.Init();

                // A login that reads and writes the tables and uses the table types.
                admin.ExecuteScalar($"CREATE USER [{Name}] FOR LOGIN [{login}]");
                admin.ExecuteScalar($"ALTER ROLE db_datareader ADD MEMBER [{Name}]");
                admin.ExecuteScalar($"ALTER ROLE db_datawriter ADD MEMBER [{Name}]");
                admin.ExecuteScalar($"GRANT EXECUTE ON SCHEMA::allors TO [{Name}]");
                if (permission.Length > 0)
                {
                    admin.ExecuteScalar(permission);
                }

                var connectionString = new SqlConnectionStringBuilder(Provisioning.ConnectionString(Name))
                {
                    IntegratedSecurity = false,
                    UserID = login,
                    Password = "validation",
                    Pooling = false,
                }.ConnectionString;

                IDatabase CreateDatabaseOfTheLogin() => new Database(new DefaultDomainDatabaseServices(), new Sql.Configuration
                {
                    ObjectFactory = new ObjectFactory(new Meta.MetaBuilder().Build(), typeof(C1)),
                    ConnectionString = connectionString,
                });

                if (!opens)
                {
                    var refusal = Assert.ThrowsAny<Exception>(() => CreateDatabaseOfTheLogin().CreateTransaction());
                    Assert.Equal("Database:\n- Grant VIEW DEFINITION on the database and remove narrower denials of metadata visibility for the login or its roles so validation can see every security policy.\n", refusal.Message);

                    using (var transaction = adminDatabase.CreateTransaction())
                    {
                        C1.Create(transaction);
                        transaction.Commit();
                    }

                    // This login can empty or rebuild the adapter's tables.
                    admin.ExecuteScalar($"GRANT CONTROL ON SCHEMA::allors TO [{Name}]; GRANT CREATE TABLE, CREATE TYPE TO [{Name}]");
                    var initRefusal = Assert.ThrowsAny<Exception>(() => CreateDatabaseOfTheLogin().Init());
                    Assert.Equal(refusal.Message, initRefusal.Message);
                    Assert.Equal(1, admin.ExecuteScalar($"SELECT COUNT(*) FROM {this.TableOfObjects}"));

                    admin.ExecuteScalar($"ALTER TABLE {this.Table(this.M.C1)} ADD extra_column int");
                    var rebuildRefusal = Assert.ThrowsAny<Exception>(() => CreateDatabaseOfTheLogin().Init());
                    Assert.Contains("VIEW DEFINITION", rebuildRefusal.Message);
                    Assert.Equal(1, admin.ExecuteScalar($"SELECT COUNT(*) FROM {this.TableOfObjects}"));
                    return;
                }

                using (var transaction = CreateDatabaseOfTheLogin().CreateTransaction())
                {
                    C1.Create(transaction);
                    transaction.Commit();
                }

                // The login sees a security policy, also one in another schema than the table.
                admin.ExecuteScalar("CREATE FUNCTION dbo.made_by_hand_predicate(@o bigint) RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT 1 AS shown");
                admin.ExecuteScalar($"CREATE SECURITY POLICY dbo.made_by_hand_policy ADD FILTER PREDICATE dbo.made_by_hand_predicate(o) ON {this.Table(this.M.C1)}");

                var exception = Assert.ThrowsAny<Exception>(() => CreateDatabaseOfTheLogin().CreateTransaction());
                Assert.Contains("  - made_by_hand_policy is a security policy: the adapter creates none\n", exception.Message);
            }
            finally
            {
                // The database goes first, so that the login can be dropped.
                Provisioning.DropCreate(Name);
                master.ExecuteScalar($"DROP LOGIN [{login}]");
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
            // Both the first id and the increment are part of the identity that Init creates.
            foreach (var (seed, increment) in new[] { (2, 1), (1, 2) })
            {
                this.ExecuteScalar($"DROP TABLE {objects}");
                this.ExecuteScalar($"CREATE TABLE {objects} (o bigint IDENTITY({seed},{increment}) PRIMARY KEY, c uniqueidentifier, v bigint)");
                var invalid = Assert.ThrowsAny<Exception>(() => this.CreateDatabase().CreateTransaction());
                Assert.Contains("o needs IDENTITY(1,1): the id of the object", invalid.Message);
            }

            var c1 = this.Table(this.M.C1);
            var c2 = this.Table(this.M.C2);
            var c3 = this.Table(this.M.C3);
            var toOne = this.Table(this.M.C1.C1I12many2one);
            var c1String = this.Column(this.M.C1.C1AllorsString);
            var c2String = this.Column(this.M.C2.C2AllorsString);
            var c2Double = this.Column(this.M.C2.C2AllorsDouble);
            var c4 = this.Table(this.M.C4);
            var elsewhere = "made_by_hand." + c4.Substring(c4.IndexOf('.') + 1);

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

                // A table of another schema has the name of the table of C4. Its columns, and what it carries, do
                // not count: it is no table of the adapter.
                this.ExecuteScalar("CREATE SCHEMA made_by_hand");
                this.ExecuteScalar($"CREATE TABLE {elsewhere} (o bigint NOT NULL PRIMARY KEY, elsewhere_column int, CONSTRAINT elsewhere_check CHECK (o > 0))");
                this.ExecuteScalar($"CREATE UNIQUE INDEX elsewhere_index ON {elsewhere} (elsewhere_column)");
                this.ExecuteScalar("CREATE FUNCTION made_by_hand.elsewhere_predicate(@o bigint) RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT 1 AS shown");
                this.ExecuteScalar($"CREATE SECURITY POLICY made_by_hand.elsewhere_policy ADD FILTER PREDICATE made_by_hand.elsewhere_predicate(o) ON {elsewhere}");

                var exception = Assert.ThrowsAny<Exception>(() => this.CreateDatabase().CreateTransaction());
                Assert.Contains($"- {objects}: the objects table\n  - o is not an identity column and needs to be one: the id of the object\n  - v is an identity column and needs to be an ordinary column: the version of the object\n", exception.Message);
                Assert.Contains($"- {c1}: the table of the class C1\n  - {c1String} is masked and needs no mask: the role of the relation type C1.C1AllorsString\n  - made_by_hand is a trigger: the adapter creates none\n  - made_by_hand_check is a check constraint: the adapter creates none\n  - made_by_hand_unique is a unique constraint: the adapter creates none\n  - made_by_hand_index is a unique index: the adapter creates none\n  - made_by_hand_policy is a security policy: the adapter creates none\n", exception.Message);
                Assert.Contains($"- {c2}: the table of the class C2\n", exception.Message);
                Assert.Contains($"  - {c2String} is NOT NULL and needs to allow NULL: the role of the relation type C2.C2AllorsString\n", exception.Message);
                Assert.Contains($"  - {this.Column(this.M.C2.C2AllorsInteger)} has a default and needs none: the role of the relation type C2.C2AllorsInteger\n", exception.Message);
                Assert.Contains($"  - {c2Double} is a computed column and needs to be an ordinary column: the role of the relation type C2.C2AllorsDouble\n", exception.Message);
                Assert.Contains($"- {c3}: the table of the class C3\n  - the primary key is missing and needs to be on (o)\n", exception.Message);
                Assert.Contains($"- {toOne}: the table of the relation type C1.C1I12many2one, ManyToOne\n  - made_by_hand_reference is a foreign key: the adapter creates none\n", exception.Message);
                Assert.DoesNotContain("elsewhere", exception.Message);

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
                this.ExecuteScalar("DROP SECURITY POLICY IF EXISTS made_by_hand.elsewhere_policy");
                this.ExecuteScalar("DROP FUNCTION IF EXISTS made_by_hand.elsewhere_predicate");
                this.ExecuteScalar($"DROP TABLE IF EXISTS {elsewhere}");
                this.ExecuteScalar("DROP SCHEMA IF EXISTS made_by_hand");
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
