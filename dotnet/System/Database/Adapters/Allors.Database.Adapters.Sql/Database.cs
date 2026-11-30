// <copyright file="Database.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Runtime.ExceptionServices;
    using System.Xml;
    using Allors.Database.Tracing;
    using Caching;
    using Meta;
    using Ranges;

    public abstract class Database : IDatabase
    {
        // IsValid and ValidationMessage are separate virtual getters. A synchronous schema check keeps
        // the refusal from its own IsValid call until the caller has read the message.
        [ThreadStatic]
        private static (Database Database, string Refusal, bool ReadingMessage) currentSchemaCheck;

        private readonly ConcurrentDictionary<IObjectType, HashSet<IObjectType>> concreteClassesByObjectType;

        private readonly ConcurrentDictionary<IObjectType, IRoleType[]> sortedUnitRolesByObjectType;

        private readonly object indexesLock = new object();

        private ICacheFactory cacheFactory;

        private volatile bool indexesPresent;

        private volatile bool schemaIsValid;

        private volatile string validationMessage;

        protected Database(IDatabaseServices state, Configuration configuration)
        {
            this.Services = state;
            if (this.Services == null)
            {
                throw new Exception("Services is missing");
            }

            this.ObjectFactory = configuration.ObjectFactory;
            if (!this.ObjectFactory.MetaPopulation.IsValid)
            {
                throw new ArgumentException("Domain is invalid");
            }

            this.MetaPopulation = this.ObjectFactory.MetaPopulation;

            this.ConnectionString = configuration.ConnectionString;

            this.concreteClassesByObjectType = new ConcurrentDictionary<IObjectType, HashSet<IObjectType>>();

            this.CommandTimeout = configuration.CommandTimeout;

            this.sortedUnitRolesByObjectType = new ConcurrentDictionary<IObjectType, IRoleType[]>();

            this.CacheFactory = configuration.CacheFactory;
            this.Cache = this.CacheFactory.CreateCache();

            this.SchemaName = (configuration.SchemaName ?? "allors").ToLowerInvariant();
        }

        public abstract event ObjectNotLoadedEventHandler ObjectNotLoaded;

        public abstract event RelationNotLoadedEventHandler RelationNotLoaded;

        public IDatabaseServices Services { get; }

        public abstract IConnectionFactory ConnectionFactory
        {
            get;
            set;
        }

        public abstract IConnectionFactory ManagementConnectionFactory
        {
            get;
            set;
        }

        public ICacheFactory CacheFactory
        {
            get => this.cacheFactory;

            set => this.cacheFactory = value ?? (this.cacheFactory = new DefaultCacheFactory());
        }

        public abstract string Id { get; }

        public string SchemaName { get; }

        public IObjectFactory ObjectFactory { get; }

        public IMetaPopulation MetaPopulation { get; }

        public bool IsShared => true;

        public abstract bool IsValid
        {
            get;
        }

        protected bool SchemaIsValid => this.schemaIsValid;

        protected object SchemaLock { get; } = new object();

        public string ConnectionString { get; set; }

        protected internal ICache Cache { get; }

        public int? CommandTimeout { get; }

        public abstract Mapping Mapping
        {
            get;
        }

        internal IRanges<long> Ranges = new DefaultStructRanges<long>();

        public ITransaction CreateTransaction()
        {
            var connection = this.ConnectionFactory.Create();
            return this.CreateTransaction(connection);
        }

        public ITransaction CreateTransaction(IConnection connection)
        {
            this.CheckSchema();

            this.CheckIndexes();

            return new Transaction(this, connection, this.Services.CreateTransactionServices());
        }

        public virtual string ValidationMessage => currentSchemaCheck.Database == this && currentSchemaCheck.ReadingMessage && currentSchemaCheck.Refusal != null
            ? currentSchemaCheck.Refusal
            : this.validationMessage;

        protected bool ValidateSchema(Func<Validation> validate)
        {
            lock (this.SchemaLock)
            {
                if (!this.schemaIsValid)
                {
                    var result = validate();
                    this.validationMessage = result.Message;
                    this.schemaIsValid = result.IsValid;
                    if (currentSchemaCheck.Database == this && !currentSchemaCheck.ReadingMessage)
                    {
                        currentSchemaCheck.Refusal = result.IsValid ? null : this.validationMessage;
                    }
                }

                return this.schemaIsValid;
            }
        }

        protected void ForgetSchemaRefusal()
        {
            if (this.schemaIsValid)
            {
                return;
            }

            lock (this.SchemaLock)
            {
                if (!this.schemaIsValid)
                {
                    this.validationMessage = null;
                }
            }
        }

        private void CheckSchema()
        {
            if (this.schemaIsValid && currentSchemaCheck.Database == null)
            {
                if (!this.IsValid)
                {
                    throw new Exception(this.ValidationMessage);
                }

                return;
            }

            var previous = currentSchemaCheck;
            currentSchemaCheck = (this, null, false);
            try
            {
                if (!this.IsValid)
                {
                    currentSchemaCheck.ReadingMessage = true;
                    throw new Exception(this.ValidationMessage);
                }
            }
            finally
            {
                currentSchemaCheck = previous;
            }
        }

        /// <summary>
        /// The indexes of the schema of this adapter.
        /// </summary>
        protected abstract Indexes Indexes { get; }

        /// <summary>
        /// Ensures that the schema has the indexes that the adapter wants: it creates the ones that are missing
        /// and drops the ones of the adapter that it no longer wants. Init ensures the indexes when it empties
        /// or rebuilds the tables, and a load ensures them after its rows. A database object refuses its first
        /// transaction while an index is missing. A deployment calls this for a database that it keeps, with
        /// a login that may create an index on the tables.
        /// </summary>
        public void EnsureIndexes() => this.EnsureIndexes(null);

        // Init ensures the indexes while truncating a valid schema. After a rebuild, validate the schema
        // and create any required indexes that the rebuild has not already created.
        protected void EnsureIndexes(Func<bool> initialize)
        {
            lock (this.indexesLock)
            {
                this.ForgetIndexes();
                if (initialize == null || initialize())
                {
                    this.CheckSchema();

                    this.Indexes.Ensure();
                }

                this.indexesPresent = true;
            }
        }

        /// <summary>
        /// Clears the result of an earlier index check.
        /// </summary>
        protected void ForgetIndexes() => this.indexesPresent = false;

        // A load can commit rows before the reader fails. Empty the tables before repairing the indexes,
        // so that an index error during recovery still leaves the population empty.
        protected void RecoverFromFailedLoad(Exception loadError, Action emptyDatabase)
        {
            try
            {
                emptyDatabase();
                this.EnsureIndexes();
            }
            catch (Exception recoveryError)
            {
                throw new AggregateException("Loading the population failed and recovery also failed. Correct both errors before retrying the load.", loadError, recoveryError);
            }

            ExceptionDispatchInfo.Capture(loadError).Throw();
        }

        // A database object reads the indexes of the schema once, before its first transaction, and changes
        // nothing. While the schema lacks an index, every transaction reads them again and is refused.
        private void CheckIndexes()
        {
            if (this.indexesPresent)
            {
                return;
            }

            lock (this.indexesLock)
            {
                if (!this.indexesPresent)
                {
                    this.Indexes.Check();
                    this.indexesPresent = true;
                }
            }
        }

        public abstract void Init();

        public abstract void Load(XmlReader reader);

        public abstract void Save(XmlWriter writer);

        public ISink Sink { get; set; }

        public override string ToString() => "Population[driver=Sql, type=Connected, id=" + this.GetHashCode() + "]";

        ITransaction IDatabase.CreateTransaction() => this.CreateTransaction();

        public bool ContainsClass(IObjectType container, IObjectType containee)
        {
            if (container.IsClass)
            {
                return container.Equals(containee);
            }

            var concreteClasses = this.concreteClassesByObjectType.GetOrAdd(
                container,
                key => new HashSet<IObjectType>(((IInterface)key).DatabaseClasses));

            return concreteClasses.Contains(containee);
        }


        internal Type GetDomainType(IObjectType objectType) => this.ObjectFactory.GetType(objectType);

        public IRoleType[] GetSortedUnitRolesByObjectType(IObjectType objectType) =>
            this.sortedUnitRolesByObjectType.GetOrAdd(
                objectType,
                key =>
                {
                    var sortedUnitRoleList = new List<IRoleType>(((IComposite)key).DatabaseRoleTypes.Where(r => r.ObjectType.IsUnit));
                    sortedUnitRoleList.Sort();
                    return sortedUnitRoleList.ToArray();
                });
    }
}
