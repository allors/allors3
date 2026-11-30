// <copyright file="Database.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    using System;
    using System.Xml;
    using global::Npgsql;

    public class Database : Sql.Database
    {
        private IConnectionFactory connectionFactory;

        private IConnectionFactory managementConnectionFactory;

        private Mapping mapping;

        private bool? isValid;

        private string validationMessage;

        private readonly object lockObject = new object();

        public Database(IDatabaseServices state, Configuration configuration) : base(state, configuration)
        {
            this.connectionFactory = configuration.ConnectionFactory;
            this.managementConnectionFactory = configuration.ManagementConnectionFactory;

            var connectionStringBuilder = new NpgsqlConnectionStringBuilder(this.ConnectionString);

            // PostgreSQL folds unquoted identifiers to lower-case and Provisioning creates databases that
            // way, so normalize the connect database name to match (e.g. a configured 'AllorsCore' would
            // otherwise try to connect to a database that was actually created as 'allorscore').
            if (!string.IsNullOrWhiteSpace(connectionStringBuilder.Database))
            {
                connectionStringBuilder.Database = connectionStringBuilder.Database.ToLowerInvariant();
                this.ConnectionString = connectionStringBuilder.ConnectionString;
            }

            var applicationName = connectionStringBuilder.ApplicationName?.Trim();
            if (!string.IsNullOrWhiteSpace(applicationName))
            {
                this.Id = applicationName;
            }
            else if (!string.IsNullOrWhiteSpace(connectionStringBuilder.Database))
            {
                this.Id = connectionStringBuilder.Database;
            }
            else
            {
                using var connection = new NpgsqlConnection(this.ConnectionString);
                connection.Open();
                this.Id = connection.Database.ToLowerInvariant();
            }

            this.Services.OnInit(this);
        }

        public override event ObjectNotLoadedEventHandler ObjectNotLoaded;

        public override event RelationNotLoadedEventHandler RelationNotLoaded;

        public override IConnectionFactory ConnectionFactory
        {
            get => this.connectionFactory ??= new ConnectionFactory(this);

            set => this.connectionFactory = value;
        }

        public override IConnectionFactory ManagementConnectionFactory
        {
            get => this.managementConnectionFactory ??= new ConnectionFactory(this);

            set => this.managementConnectionFactory = value;
        }

        public override string Id { get; }

        public override bool IsValid
        {
            get
            {
                // A database object validates the schema until it is valid, and keeps that result. While the
                // schema is missing or invalid, every transaction validates it again and is refused: another
                // database object, of this process or of another one, may build the schema.
                if (this.isValid != true)
                {
                    lock (this.lockObject)
                    {
                        if (this.isValid != true)
                        {
                            var validateResult = new Validation(this);
                            this.isValid = validateResult.IsValid;
                            this.validationMessage = validateResult.Message;
                        }
                    }
                }

                return this.isValid.Value;
            }
        }

        public override Sql.Mapping Mapping
        {
            get
            {
                if (this.ObjectFactory.MetaPopulation != null && this.mapping == null)
                {
                    this.mapping = new Mapping(this);
                }

                return this.mapping;
            }
        }

        public override string ValidationMessage => this.validationMessage;

        protected override Sql.Indexes Indexes => new Indexes(this);

        public override void Init() => this.EnsureIndexes(() => this.Initialize(ensureIndexes: true));

        // Returns true when the schema had to be rebuilt.
        private bool Initialize(bool ensureIndexes)
        {
            try
            {
                return new Initialization(this).Execute(ensureIndexes);
            }
            finally
            {
                // A refusal is not kept: the schema that was missing or invalid may have been built, and it is
                // validated again. The tables may be new, so what this object knew of the indexes no longer
                // holds.
                if (this.isValid == false)
                {
                    this.isValid = null;
                    this.validationMessage = null;
                }

                this.ForgetIndexes();

                this.mapping = null;
                this.Cache.Invalidate();
                this.Services.OnInit(this);
            }
        }

        public override void Load(XmlReader reader)
        {
            lock (this)
            {
                // Without the indexes: a table that is built here gets them once it holds its rows.
                this.Initialize(ensureIndexes: false);

                using (var connection = new NpgsqlConnection(this.ConnectionString))
                {
                    try
                    {
                        connection.Open();

                        var load = new Load(this, connection, this.ObjectNotLoaded, this.RelationNotLoaded);
                        load.Execute(reader);

                        connection.Close();
                    }
                    catch (Exception e)
                    {
                        try
                        {
                            connection.Close();
                        }
                        finally
                        {
                            this.RecoverFromFailedLoad(e, () => this.Initialize(ensureIndexes: false));
                        }
                    }
                }

                // The indexes are built on the loaded rows. When that fails the rows stay.
                this.EnsureIndexes();
            }
        }

        public override void Save(XmlWriter writer)
        {
            lock (this.lockObject)
            {
                var transaction = new ManagementTransaction(this, this.ManagementConnectionFactory);
                try
                {
                    var save = new Save(this, writer);
                    save.Execute(transaction);
                }
                finally
                {
                    transaction.Rollback();
                }
            }
        }
    }
}
