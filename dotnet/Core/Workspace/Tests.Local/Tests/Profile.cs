// <copyright file="Profile.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System;
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Database;
    using Allors.Database.Adapters;
    using Allors.Database.Configuration;
    using Allors.Database.Domain;
    using Allors.Database.Services;
    using Allors.Ranges;
    using Allors.Workspace;
    using Allors.Workspace.Adapters;
    using Allors.Workspace.Derivations;
    using Allors.Workspace.Domain;
    using Allors.Workspace.Meta;
    using Allors.Workspace.Meta.Lazy;
    using Microsoft.Extensions.Configuration;
    using Configuration = Allors.Workspace.Adapters.Local.Configuration;
    using DatabaseConnection = Allors.Workspace.Adapters.Local.DatabaseConnection;
    using IWorkspaceServices = Allors.Workspace.IWorkspaceServices;
    using Person = Allors.Workspace.Domain.Person;
    using User = Allors.Database.Domain.User;

    public class Profile : IProfile
    {
        private readonly Func<IRanges<long>> rangesFactory;
        private readonly Func<IWorkspaceServices> servicesBuilder;
        private readonly Configuration configuration;

        private User user;

        public IDatabase Database { get; }

        public DatabaseConnection DatabaseConnection { get; private set; }

        IWorkspace IProfile.Workspace => this.Workspace;

        public IWorkspace Workspace { get; private set; }

        public M M => this.Workspace.Services.Get<M>();

        public Profile(Fixture fixture)
        {
            this.rangesFactory = () => new DefaultStructRanges<long>();
            this.servicesBuilder = () => new WorkspaceServices();

            var metaPopulation = new MetaBuilder().Build();
            var objectFactory = new ReflectionObjectFactory(metaPopulation, typeof(Person));
            var rules = new IRule[] { new PersonSessionFullNameRule(metaPopulation) };
            this.configuration = new Configuration("Default", metaPopulation, objectFactory, rules);

            // The adapter comes from the configuration root that ALLORS_CONFIG_ROOT names.
            var databaseConfiguration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();
            databaseConfiguration.Require("adapter");
            if (DatabaseBuilder.HasDatabaseServer(databaseConfiguration["adapter"]))
            {
                databaseConfiguration.Require("ConnectionStrings:DefaultConnection");
            }

            this.Database = new DatabaseBuilder(
                new DefaultDatabaseServices(fixture.Engine),
                databaseConfiguration,
                new ObjectFactory(fixture.M, typeof(Allors.Database.Domain.Person))).Build();

            this.Database.Init();

            var config = new Config();
            new Setup(this.Database, config).Apply();

            using var transaction = this.Database.CreateTransaction();

            var administrator = new PersonBuilder(transaction).WithUserName("administrator").Build();
            new UserGroups(transaction).Administrators.AddMember(administrator);
            transaction.Services.Get<IUserService>().User = administrator;

            new TestPopulation(transaction).Apply();
            transaction.Derive();
            transaction.Commit();
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public Task DisposeAsync() => Task.CompletedTask;

        public IWorkspace CreateExclusiveWorkspace() => this.CreateExclusiveWorkspace(null);

        public IWorkspace CreateExclusiveWorkspace(string workspaceName)
        {
            var configuration = workspaceName == null
                ? this.configuration
                : new Configuration(workspaceName, this.configuration.MetaPopulation, (ReflectionObjectFactory)this.configuration.ObjectFactory, this.configuration.Rules);
            var database = new DatabaseConnection(configuration, this.Database, this.servicesBuilder, this.rangesFactory) { UserId = this.user.Id };
            return database.CreateWorkspace();
        }
        public IWorkspace CreateWorkspace() => this.DatabaseConnection.CreateWorkspace();

        // Takes C2 out of the classes of the default workspace, in the database of this profile alone. A role whose type is
        // the interface I12 stays in the workspace for C1, and can hold an object of C2. The permissions of the workspace
        // are built first, so the user can still read the roles of a C2 object: only its class leaves it out of a pull.
        public void TakeC2OutOfTheWorkspace()
        {
            this.Database.Services.Get<ISecurity>();
            this.Database.Services.Get<IMetaCache>().GetWorkspaceClasses("Default").Remove(this.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().C2);
        }

        public Task<long> SetupUnitSample(int step)
        {
            using var transaction = this.Database.CreateTransaction();
            return Task.FromResult(new TestUnitSample(transaction).Apply(step).Id);
        }

        public Task Login(string userName)
        {
            using var transaction = this.Database.CreateTransaction();
            this.user = new Users(transaction).Extent().ToArray().First(v => v.UserName.Equals(userName, StringComparison.InvariantCultureIgnoreCase));
            transaction.Services.Get<IUserService>().User = this.user;

            this.DatabaseConnection = new DatabaseConnection(this.configuration, this.Database, this.servicesBuilder, this.rangesFactory) { UserId = this.user.Id };

            this.Workspace = this.DatabaseConnection.CreateWorkspace();

            return Task.CompletedTask;
        }
    }
}
