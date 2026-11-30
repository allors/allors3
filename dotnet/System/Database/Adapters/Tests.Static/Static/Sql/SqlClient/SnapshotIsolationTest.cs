// <copyright file="SnapshotIsolationTest.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.SqlClient
{
    using Meta;
    using Xunit;
    using C1 = Domain.C1;

    // SQL Server switches snapshot isolation off only once every snapshot transaction that was open when the
    // statement started has ended, in whatever database of the server. Beside the other test classes that takes
    // as long as their longest transaction. The facts that switch it off are in this collection: xunit runs it
    // after the classes that run beside each other.
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class SnapshotIsolationCollection
    {
        public const string Name = "Snapshot isolation";
    }

    [Collection(SnapshotIsolationCollection.Name)]
    public class SnapshotIsolationTest
    {
        // Init allows snapshot isolation, and it decides on the tables and the table types alone whether it builds
        // the schema again: a schema that is valid apart from the option is emptied, and its tables stay.
        [Fact]
        public void InitEmptiesAValidSchemaWhenSnapshotIsolationIsOff()
        {
            const string Name = "SnapshotIsolationTest";
            Provisioning.DropCreate(Name);
            var profile = new Profile(Name);
            var database = (Database)profile.CreateDatabase();
            database.Init();

            using (var transaction = database.CreateTransaction())
            {
                C1.Create(transaction);
                transaction.Commit();
            }

            var c1 = database.Mapping.TableNameForObjectByClass[((MetaPopulation)database.MetaPopulation).C1];
            var table = profile.ExecuteScalar($"SELECT OBJECT_ID('{c1}')");

            profile.ExecuteScalar("ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION OFF");

            database.Init();

            // The table is the one that stood there, and it is empty.
            Assert.Equal(table, profile.ExecuteScalar($"SELECT OBJECT_ID('{c1}')"));
            Assert.Equal(0, profile.ExecuteScalar($"SELECT COUNT(*) FROM {c1}"));

            // Init has allowed snapshot isolation again.
            using (var transaction = database.CreateTransaction())
            {
                C1.Create(transaction);
                transaction.Commit();
            }
        }
    }
}
