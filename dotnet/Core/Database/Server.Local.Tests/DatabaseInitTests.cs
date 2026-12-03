// <copyright file="DatabaseInitTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System;
    using System.IO;
    using System.Xml;
    using Allors.Database;
    using Allors.Database.Adapters;
    using Allors.Database.Configuration;
    using Allors.Database.Configuration.Derivations.Default;
    using Allors.Database.Domain;
    using Allors.Database.Meta;
    using Microsoft.Extensions.Configuration;
    using Xunit;
    using C1 = Allors.Database.Domain.C1;
    using Person = Allors.Database.Domain.Person;
    using Permissions = Allors.Database.Domain.Permissions;

    /// <summary>
    /// A database that lives longer than its population, as the Core test server's does: Init replaces the
    /// population while the database and its services stay.
    /// </summary>
    public class DatabaseInitTests
    {
        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void RestoreKeepsTheRevocationsOfEachPopulation(bool commit, bool workspace)
        {
            var m = new MetaBuilder().Build();
            var services = new DefaultDatabaseServices(new Engine(Rules.Create(m)));
            var database = new Allors.Database.Adapters.Snapshot.Database(services,
                new Allors.Database.Adapters.Snapshot.Configuration { ObjectFactory = new ObjectFactory(m, typeof(C1)) });

            Allors.Database.Security.IAccessControlList GetAcl(ISecurity security, Person user) => workspace
                ? new WorkspaceAclsService(security, services.Get<IWorkspaceMask>(), user).Create("Default")[user]
                : new DatabaseAccessControl(security, user)[user];

            new Setup(database, new Config()).Apply();
            var restorePoint = database.TakeRestorePoint();

            using var original = database.CreateTransaction();
            var administrator = (Person)new Users(original).FindBy(m.User.UserName, "jane@example.com");
            var write = new Permissions(original).Get(m.Person, m.Person.FirstName, Allors.Operations.Write);
            var originalRevocation = new RevocationBuilder(original).WithDeniedPermission(write).Build();
            administrator.AddRevocation(originalRevocation);
            original.Commit();
            var originalSecurity = services.Get<ISecurity>();
            Assert.False(GetAcl(originalSecurity, administrator).CanWrite(m.Person.FirstName));

            database.Restore(restorePoint);
            using var current = database.CreateTransaction();
            var currentAdministrator = (Person)current.Instantiate(administrator.Id);
            var read = new Permissions(current).Get(m.Person, m.Person.FirstName, Allors.Operations.Read);
            var currentRevocation = new RevocationBuilder(current).WithDeniedPermission(read).Build();
            currentAdministrator.AddRevocation(currentRevocation);
            current.Commit();
            Assert.Equal(originalRevocation.Id, currentRevocation.Id);
            Assert.Equal(originalRevocation.Strategy.ObjectVersion, currentRevocation.Strategy.ObjectVersion);

            // The original transaction still sees the valid revocation, even through the current security service.
            var currentSecurity = services.Get<ISecurity>();
            var originalAcl = GetAcl(currentSecurity, administrator);
            Assert.True(originalAcl.CanRead(m.Person.FirstName));
            Assert.False(originalAcl.CanWrite(m.Person.FirstName));
            var error = Assert.Throws<InvalidOperationException>(() => GetAcl(currentSecurity, currentAdministrator));
            Assert.Contains("read permission", error.Message);

            // A transaction that advances past the restore must also see the invalid revocation through its original service.
            if (commit)
            {
                original.Commit();
            }
            else
            {
                original.Rollback();
            }

            error = Assert.Throws<InvalidOperationException>(() => GetAcl(originalSecurity, administrator));
            Assert.Contains("read permission", error.Message);
        }

        [Fact]
        public void InitForgetsTheObjectsOfThePreviousPopulation()
        {
            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();
            var metaPopulation = new MetaBuilder().Build();
            var engine = new Engine(Rules.Create(metaPopulation));
            var database = new DatabaseBuilder(new DefaultDatabaseServices(engine), configuration, new ObjectFactory(metaPopulation, typeof(C1))).Build();

            database.Init();
            new Setup(database, new Config()).Apply();

            using (var transaction = database.CreateTransaction())
            {
                // Resolving the group caches its id in the services of the database.
                Assert.Equal(UserGroups.AdministratorsId, new UserGroups(transaction).Administrators.UniqueId);
            }

            database.Init();

            using (var transaction = database.CreateTransaction())
            {
                // An object created before the new setup shifts every id: a cached id would name another object on
                // an adapter that restarts its ids, and no object on one that continues them.
                new C1Builder(transaction).Build();
                transaction.Commit();
            }

            new Setup(database, new Config()).Apply();

            using (var transaction = database.CreateTransaction())
            {
                var administrators = new UserGroups(transaction).Administrators;
                Assert.Equal(UserGroups.AdministratorsId, administrators.UniqueId);
                Assert.Equal(administrators, Assert.Single(new Grants(transaction).Administrator.SubjectGroups));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LoadPreservesAdministratorAccess(bool memory)
        {
            var metaPopulation = new MetaBuilder().Build();
            var engine = new Engine(Rules.Create(metaPopulation));
            var services = new DefaultDatabaseServices(engine);
            var objectFactory = new ObjectFactory(metaPopulation, typeof(C1));
            // The configured adapter is Snapshot on the config/snapshot root, and SQL Server or PostgreSQL in their CI legs.
            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();
            IDatabase database = memory
                ? new Allors.Database.Adapters.Memory.Database(services, new Allors.Database.Adapters.Memory.Configuration { ObjectFactory = objectFactory })
                : new DatabaseBuilder(services, configuration, objectFactory).Build();

            database.Init();
            new Setup(database, new Config()).Apply();

            long administratorId;
            using (var transaction = database.CreateTransaction())
            {
                var administrator = new Users(transaction).FindBy(metaPopulation.User.UserName, "jane@example.com");
                administratorId = administrator.Id;

                Assert.Equal(UserGroups.AdministratorsId, new UserGroups(transaction).Administrators.UniqueId);
                var accessControl = new DatabaseAccessControl(database.Services.Get<ISecurity>(), administrator);
                Assert.True(accessControl[administrator].CanRead(metaPopulation.Person.FirstName));
            }

            using var population = new MemoryStream();
            using (var writer = XmlWriter.Create(population, new XmlWriterSettings { CloseOutput = false }))
            {
                database.Save(writer);
            }

            population.Position = 0;
            using (var reader = XmlReader.Create(population))
            {
                database.Load(reader);
            }

            using (var transaction = database.CreateTransaction())
            {
                var administrator = Assert.IsType<Person>(transaction.Instantiate(administratorId));
                Assert.Equal("Jane", administrator.FirstName);
                Assert.Equal(UserGroups.AdministratorsId, new UserGroups(transaction).Administrators.UniqueId);

                var accessControl = new DatabaseAccessControl(database.Services.Get<ISecurity>(), administrator);
                Assert.True(accessControl[administrator].CanRead(metaPopulation.Person.FirstName));
            }
        }
    }
}
