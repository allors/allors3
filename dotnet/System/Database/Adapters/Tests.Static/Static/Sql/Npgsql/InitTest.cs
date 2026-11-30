// <copyright file="InitTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System;
    using System.Threading;
    using global::Npgsql;
    using Xunit;
    using C1 = Domain.C1;

    public class InitTest : Sql.InitTest, IClassFixture<Fixture<InitTest>>
    {
        private readonly Profile profile;

        public InitTest() => this.profile = new Profile(this.GetType().Name);

        public override void Dispose() => this.profile.Dispose();

        [Fact]
        public void InitRebuildsTablesWithoutColumns()
        {
            this.CreateDatabase().Init();
            try
            {
                this.ExecuteScalar("CREATE TABLE allors.allors_stale ()");
                this.ExecuteScalar($"ALTER TABLE {this.TableOfObjects} DROP COLUMN o, DROP COLUMN c, DROP COLUMN v");

                var database = this.CreateDatabase();
                var exception = Assert.ThrowsAny<Exception>(() => database.CreateTransaction());
                Assert.Contains("Obsolete Tables:\n- allors.allors_stale: a table that is not of the model", exception.Message);
                Assert.Contains($"Invalid Tables:\n- {this.TableOfObjects}: the objects table\n  - o is missing: the id of the object", exception.Message);

                database.Init();
                Assert.True((bool)this.ExecuteScalar("SELECT to_regclass('allors.allors_stale') IS NULL"));
                using var transaction = database.CreateTransaction();
                C1.Create(transaction);
                transaction.Commit();
            }
            finally
            {
                this.ExecuteScalar("DROP TABLE IF EXISTS allors.allors_stale");
                this.ExecuteScalar($"DROP TABLE IF EXISTS {this.TableOfObjects}");
            }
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
            var c4 = this.Table(this.M.C4);
            var toOne = this.Table(this.M.C1.C1I12many2one);
            var many2many = this.Table(this.M.C1.C1C2many2manies);
            var a = AssociationColumnOfRelationTable(this.M.C1.C1C2many2manies);
            var r = RoleColumnOfRelationTable(this.M.C1.C1C2many2manies);
            var c2Double = this.Column(this.M.C2.C2AllorsDouble);
            var c2Boolean = this.Column(this.M.C2.C2AllorsBoolean);
            var c4String = this.Column(this.M.C4.C4AllorsString);

            // The start, the increment and the cycle are part of the identity that Init creates.
            foreach (var options in new[] { "SET MINVALUE 0 SET START WITH 0", "SET INCREMENT BY 2", "SET CYCLE" })
            {
                this.ExecuteScalar($"ALTER TABLE {objects} ALTER COLUMN o {options}");
                try
                {
                    var invalid = Assert.ThrowsAny<Exception>(() => this.CreateDatabase().CreateTransaction());
                    Assert.Contains($"- {objects}: the objects table\n  - o needs an identity with START WITH 1, INCREMENT BY 1 and NO CYCLE: the id of the object\n", invalid.Message);
                }
                finally
                {
                    this.ExecuteScalar($"ALTER TABLE {objects} ALTER COLUMN o SET MINVALUE 1 SET START WITH 1 SET INCREMENT BY 1 SET NO CYCLE");
                }
            }

            try
            {
                // The table of C1 carries a trigger, a rule, three constraints, a unique index and a policy, and
                // has row level security.
                this.ExecuteScalar("CREATE FUNCTION allors.made_by_hand() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NULL; END $$");
                this.ExecuteScalar($"CREATE TRIGGER made_by_hand AFTER INSERT ON {c1} FOR EACH ROW EXECUTE FUNCTION allors.made_by_hand()");
                this.ExecuteScalar($"CREATE RULE made_by_hand_rule AS ON UPDATE TO {c1} DO ALSO NOTIFY made_by_hand");
                this.ExecuteScalar($"ALTER TABLE {c1} ADD CONSTRAINT made_by_hand_check CHECK (o > 0)");
                this.ExecuteScalar($"ALTER TABLE {c1} ADD CONSTRAINT made_by_hand_exclusion EXCLUDE (o WITH =)");
                this.ExecuteScalar($"ALTER TABLE {c1} ADD CONSTRAINT made_by_hand_unique UNIQUE ({this.Column(this.M.C1.C1AllorsString)})");
                this.ExecuteScalar($"CREATE UNIQUE INDEX made_by_hand_index ON {c1} ({this.Column(this.M.C1.C1AllorsInteger)})");
                this.ExecuteScalar($"CREATE POLICY made_by_hand_policy ON {c1} USING (true)");
                this.ExecuteScalar($"ALTER TABLE {c1} ENABLE ROW LEVEL SECURITY");

                // The table of C2 is unlogged. One of its role columns does not allow NULL, one has a default and
                // one is generated.
                this.ExecuteScalar($"ALTER TABLE {c2} SET UNLOGGED");
                this.ExecuteScalar($"ALTER TABLE {c2} ALTER COLUMN {this.Column(this.M.C2.C2AllorsString)} SET NOT NULL");
                this.ExecuteScalar($"ALTER TABLE {c2} ALTER COLUMN {this.Column(this.M.C2.C2AllorsInteger)} SET DEFAULT 1");
                this.ExecuteScalar($"ALTER TABLE {c2} DROP COLUMN {c2Double}, ADD COLUMN {c2Double} double precision GENERATED ALWAYS AS (1) STORED");
                this.ExecuteScalar("CREATE SCHEMA made_by_hand");
                this.ExecuteScalar("CREATE DOMAIN made_by_hand.only_true AS boolean DEFAULT true NOT NULL CONSTRAINT made_by_hand_domain_check CHECK (VALUE)");
                this.ExecuteScalar($"ALTER TABLE {c2} ALTER COLUMN {c2Boolean} TYPE made_by_hand.only_true");

                // The table of C3 has no primary key.
                var key = this.ExecuteScalar($"SELECT conname FROM pg_constraint WHERE conrelid = '{c3}'::regclass AND contype = 'p'");
                this.ExecuteScalar($"ALTER TABLE {c3} DROP CONSTRAINT {key}");

                // The objects table numbers its versions, not its objects.
                this.ExecuteScalar($"ALTER TABLE {objects} ALTER COLUMN o DROP IDENTITY");
                this.ExecuteScalar($"ALTER TABLE {objects} ALTER COLUMN v SET NOT NULL, ALTER COLUMN v ADD GENERATED BY DEFAULT AS IDENTITY");

                // The table of a relation type refers to the objects table.
                this.ExecuteScalar($"ALTER TABLE {toOne} ADD CONSTRAINT made_by_hand_reference FOREIGN KEY ({AssociationColumnOfRelationTable(this.M.C1.C1I12many2one)}) REFERENCES {objects} (o)");

                // The table of another relation type is a partitioned table, and carries a check constraint.
                this.ExecuteScalar($"DROP TABLE {many2many}");
                this.ExecuteScalar($"CREATE TABLE {many2many} ({a} bigint, {r} bigint, PRIMARY KEY ({a}, {r})) PARTITION BY HASH ({a})");
                this.ExecuteScalar($"ALTER TABLE {many2many} ADD CONSTRAINT made_by_hand_partitioned CHECK ({a} > 0)");
                this.ExecuteScalar($"CREATE TABLE made_by_hand.middle PARTITION OF {many2many} FOR VALUES WITH (MODULUS 1, REMAINDER 0) PARTITION BY HASH ({a})");
                this.ExecuteScalar($"CREATE TABLE made_by_hand.leaf PARTITION OF made_by_hand.middle FOR VALUES WITH (MODULUS 1, REMAINDER 0)");
                this.ExecuteScalar("CREATE TRIGGER made_by_hand_leaf_trigger BEFORE INSERT ON made_by_hand.leaf FOR EACH ROW EXECUTE FUNCTION allors.made_by_hand()");
                this.ExecuteScalar($"ALTER TABLE made_by_hand.leaf ADD CONSTRAINT made_by_hand_leaf_check CHECK ({r} > 0)");
                this.ExecuteScalar($"CREATE UNIQUE INDEX made_by_hand_leaf_index ON made_by_hand.leaf ({r})");
                this.ExecuteScalar("ALTER TABLE made_by_hand.leaf SET UNLOGGED");

                // The table of C4 is a partitioned table without a primary key, whose class column does not allow
                // NULL. Its partition does not let the id be NULL either, which a key needs anyway, nor a role, which
                // needs to allow NULL.
                this.ExecuteScalar($"CREATE TABLE made_by_hand.columns_of_c4 (LIKE {c4})");
                this.ExecuteScalar($"DROP TABLE {c4}");
                this.ExecuteScalar($"CREATE TABLE {c4} (LIKE made_by_hand.columns_of_c4) PARTITION BY HASH (o)");
                this.ExecuteScalar("DROP TABLE made_by_hand.columns_of_c4");
                this.ExecuteScalar($"ALTER TABLE {c4} ALTER COLUMN o DROP NOT NULL, ALTER COLUMN c SET NOT NULL");
                this.ExecuteScalar($"CREATE TABLE made_by_hand.c4_partition PARTITION OF {c4} FOR VALUES WITH (MODULUS 1, REMAINDER 0)");
                this.ExecuteScalar($"ALTER TABLE made_by_hand.c4_partition ALTER COLUMN o SET NOT NULL, ALTER COLUMN {c4String} SET NOT NULL");

                // A table of another schema has the name of the table of C4, carries a check constraint and has an
                // unlogged partition. It is no table of the adapter.
                var elsewhere = "made_by_hand." + c4.Substring(c4.IndexOf('.') + 1);
                this.ExecuteScalar($"CREATE TABLE {elsewhere} (o bigint, CONSTRAINT made_by_hand_elsewhere CHECK (o > 0)) PARTITION BY HASH (o)");
                this.ExecuteScalar($"CREATE UNLOGGED TABLE made_by_hand.elsewhere_partition PARTITION OF {elsewhere} FOR VALUES WITH (MODULUS 1, REMAINDER 0)");
                this.ExecuteScalar($"CREATE TABLE allors.\"ALLORS_O\" (LIKE {objects} INCLUDING ALL, CONSTRAINT made_by_hand_uppercase CHECK (v > 0))");

                var exception = Assert.ThrowsAny<Exception>(() => this.CreateDatabase().CreateTransaction());
                Assert.Contains($"- {objects}: the objects table\n  - o is not an identity column and needs to be one: the id of the object\n  - v is an identity column and needs to be an ordinary column: the version of the object\n", exception.Message);
                Assert.Contains($"- {c1}: the table of the class C1\n  - row level security is on and needs to be off\n  - made_by_hand is a trigger: the adapter creates none\n  - made_by_hand_rule is a rule: the adapter creates none\n  - made_by_hand_check is a check constraint: the adapter creates none\n  - made_by_hand_unique is a unique constraint: the adapter creates none\n  - made_by_hand_exclusion is an exclusion constraint: the adapter creates none\n  - made_by_hand_index is a unique index: the adapter creates none\n  - made_by_hand_policy is a policy: the adapter creates none\n", exception.Message);
                Assert.Contains($"- {c2}: the table of the class C2\n", exception.Message);
                Assert.Contains($"  - {this.Column(this.M.C2.C2AllorsString)} is NOT NULL and needs to allow NULL: the role of the relation type C2.C2AllorsString\n", exception.Message);
                Assert.Contains($"  - {this.Column(this.M.C2.C2AllorsInteger)} has a default and needs none: the role of the relation type C2.C2AllorsInteger\n", exception.Message);
                Assert.Contains($"  - {c2Double} is a generated column and needs to be an ordinary column: the role of the relation type C2.C2AllorsDouble\n", exception.Message);
                Assert.Contains($"  - {c2Boolean} is NOT NULL and needs to allow NULL: the role of the relation type C2.C2AllorsBoolean\n", exception.Message);
                Assert.Contains($"  - {c2Boolean} has a default and needs none: the role of the relation type C2.C2AllorsBoolean\n", exception.Message);
                Assert.Contains($"  - made_by_hand_domain_check is a check constraint on the domain of {c2Boolean}", exception.Message);
                Assert.Contains("  - the table is UNLOGGED and needs to be LOGGED\n", exception.Message);
                Assert.Contains($"- {c3}: the table of the class C3\n  - the primary key is missing and needs to be on (o)\n", exception.Message);
                Assert.Contains($"- {toOne}: the table of the relation type C1.C1I12many2one, ManyToOne\n  - made_by_hand_reference is a foreign key: the adapter creates none\n", exception.Message);
                Assert.Contains($"- {many2many}: the table of the relation type C1.C1C2many2manies, ManyToMany\n  - made_by_hand_partitioned is a check constraint: the adapter creates none\n", exception.Message);
                Assert.Contains("  - made_by_hand_leaf_trigger is a trigger on partition made_by_hand.leaf", exception.Message);
                Assert.Contains("  - made_by_hand_leaf_check is a check constraint on partition made_by_hand.leaf", exception.Message);
                Assert.Contains("  - made_by_hand_leaf_index is a unique index on partition made_by_hand.leaf", exception.Message);
                Assert.Contains("  - the partition made_by_hand.leaf is UNLOGGED and needs to be LOGGED\n", exception.Message);
                Assert.Contains($"- {c4}: the table of the class C4\n  - the primary key is missing and needs to be on (o)\n  - \"c\" is NOT NULL and needs to allow NULL: the class of the object\n  - {c4String} is NOT NULL on partition made_by_hand.c4_partition and needs to allow NULL: the role of the relation type C4.C4AllorsString\n", exception.Message);
                Assert.DoesNotContain("made_by_hand_elsewhere", exception.Message);
                Assert.DoesNotContain("elsewhere_partition", exception.Message);
                Assert.DoesNotContain("made_by_hand_uppercase", exception.Message);

                // Init drops its tables in one statement: the foreign key between two of them holds up neither.
                database.Init();
                using (var transaction = database.CreateTransaction())
                {
                    C1.Create(transaction).C1I12many2one = Domain.C2.Create(transaction);
                    transaction.Commit();
                }
            }
            finally
            {
                this.ExecuteScalar("DROP TABLE IF EXISTS allors.\"ALLORS_O\"");
                this.ExecuteScalar("DROP FUNCTION IF EXISTS allors.made_by_hand() CASCADE");
                this.ExecuteScalar("DROP SCHEMA IF EXISTS made_by_hand CASCADE");
            }
        }

        [Fact]
        public void ASingleValuedRelationTableNeedsANonDeferrableKey()
        {
            this.CreateDatabase().Init();
            var toMany = this.M.C1.C1C2many2manies;
            var toOne = this.M.C1.C1I12many2one;
            var manyTable = this.Table(toMany);
            var singleTable = this.Table(toOne);

            void MakeKeyDeferrable(string table, string columns)
            {
                var key = this.ExecuteScalar($"SELECT conname FROM pg_constraint WHERE conrelid = '{table}'::regclass AND contype = 'p'");
                this.ExecuteScalar($"ALTER TABLE {table} DROP CONSTRAINT {key}, ADD PRIMARY KEY ({columns}) DEFERRABLE INITIALLY IMMEDIATE");
            }

            MakeKeyDeferrable(manyTable, $"{AssociationColumnOfRelationTable(toMany)}, {RoleColumnOfRelationTable(toMany)}");
            using (var transaction = this.CreateDatabase().CreateTransaction())
            {
                C1.Create(transaction).AddC1C2many2many(Domain.C2.Create(transaction));
                transaction.Commit();
            }

            MakeKeyDeferrable(singleTable, AssociationColumnOfRelationTable(toOne));
            var database = this.CreateDatabase();
            var exception = Assert.ThrowsAny<Exception>(() => database.CreateTransaction());
            Assert.Contains($"Invalid Tables:\n- {singleTable}:", exception.Message);
            Assert.Contains("must be NOT DEFERRABLE", exception.Message);

            database.Init();
            using (var transaction = database.CreateTransaction())
            {
                C1.Create(transaction).C1I12many2one = Domain.C2.Create(transaction);
                transaction.Commit();
            }
        }

        // Init tells from the size of its file whether a table holds data. A partitioned table and a table with
        // a child keep rows in the files of other tables: Init empties them whatever their size.
        [Fact]
        public void APartitionedTableAndATableWithAChildAreEmptied()
        {
            var database = this.CreateDatabase();
            database.Init();

            var many2many = this.Table(this.M.C1.C1C2many2manies);
            var a = AssociationColumnOfRelationTable(this.M.C1.C1C2many2manies);
            var r = RoleColumnOfRelationTable(this.M.C1.C1C2many2manies);
            var c2 = this.Table(this.M.C2);

            try
            {
                // The relation table of C1.C1C2many2manies as a partitioned table, and a child of the table of C2.
                this.ExecuteScalar($"DROP TABLE {many2many}");
                this.ExecuteScalar($"CREATE TABLE {many2many} ({a} bigint, {r} bigint, CONSTRAINT pk_partitioned PRIMARY KEY ({a}, {r})) PARTITION BY HASH ({a})");
                this.ExecuteScalar($"CREATE TABLE allors.partitioned_0 PARTITION OF {many2many} FOR VALUES WITH (MODULUS 1, REMAINDER 0)");
                this.ExecuteScalar($"INSERT INTO {many2many} ({a}, {r}) VALUES (1, 2)");

                this.ExecuteScalar($"CREATE TABLE allors.c2_child () INHERITS ({c2})");
                this.ExecuteScalar("INSERT INTO allors.c2_child (o) VALUES (1)");

                foreach (var table in new[] { many2many, c2 })
                {
                    Assert.Equal(0L, this.ExecuteScalar($"SELECT pg_relation_size('{table}')"));
                    Assert.Equal(1L, this.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
                }

                database.Init();

                Assert.Equal(0L, this.ExecuteScalar($"SELECT COUNT(*) FROM {many2many}"));
                Assert.Equal(0L, this.ExecuteScalar($"SELECT COUNT(*) FROM {c2}"));

                // Init has emptied the tables, not built them again.
                Assert.Equal("p", this.ExecuteScalar($"SELECT relkind::text FROM pg_class WHERE oid = '{many2many}'::regclass"));
                Assert.Equal(1L, this.ExecuteScalar($"SELECT COUNT(*) FROM pg_inherits WHERE inhparent = '{c2}'::regclass"));
            }
            finally
            {
                // The next Init builds the schema again.
                this.ExecuteScalar("DROP TABLE IF EXISTS allors.c2_child");
                this.ExecuteScalar($"DROP TABLE IF EXISTS {many2many}");
            }
        }

        // The objects table is emptied whatever its size: the numbering also starts again when the table holds no
        // page while its sequence has moved on, as after a delete of every object and a vacuum.
        [Fact]
        public void TheNumberingStartsAgainWhenTheObjectsTableHoldsNoPage()
        {
            var database = this.CreateDatabase();
            database.Init();

            using (var transaction = database.CreateTransaction())
            {
                C1.Create(transaction);
                C1.Create(transaction);
                transaction.Commit();
            }

            // Emptied by hand, which leaves the sequence where it is.
            this.ExecuteScalar($"TRUNCATE TABLE {this.TableOfObjects}, {this.Table(this.M.C1)}");
            Assert.Equal(0L, this.ExecuteScalar($"SELECT pg_relation_size('{this.TableOfObjects}')"));

            database.Init();

            using (var transaction = database.CreateTransaction())
            {
                Assert.Equal(1, C1.Create(transaction).Id);
            }
        }

        // Init locks its tables before it looks which of them hold data. A transaction that has read a table
        // holds that table: Init waits for the transaction, and empties what the transaction then wrote.
        [Fact]
        public void InitWaitsForATransactionThatHasReadATable()
        {
            var database = (Database)this.CreateDatabase();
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
                using (var connection = new NpgsqlConnection(database.ConnectionString))
                {
                    connection.Open();
                    using (var transaction = connection.BeginTransaction())
                    {
                        using (var command = new NpgsqlCommand($"SELECT COUNT(*) FROM {c2}", connection, transaction))
                        {
                            Assert.Equal(0L, command.ExecuteScalar());
                        }

                        thread.Start();
                        started = true;
                        Assert.False(thread.Join(TimeSpan.FromSeconds(2)), "Init did not wait for the transaction that has read the table.");

                        using (var command = new NpgsqlCommand($"INSERT INTO {c2} (o) VALUES (1)", connection, transaction))
                        {
                            command.ExecuteNonQuery();
                        }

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
            Assert.Equal(0L, this.ExecuteScalar($"SELECT COUNT(*) FROM {c2}"));
        }

        protected override IDatabase CreateDatabase() => this.profile.CreateDatabase();

        protected override object ExecuteScalar(string sql) => this.profile.ExecuteScalar(sql);
    }
}
