// <copyright file="v.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters.Local
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using Database;
    using Database.Domain;
    using Database.Security;
    using Database.Services;
    using Meta;
    using Ranges;
    using IRoleType = Database.Meta.IRoleType;

    public class DatabaseConnection : Adapters.DatabaseConnection
    {
        private readonly ConcurrentDictionary<long, DatabaseRecord> recordsById;

        private readonly Func<IWorkspaceServices> servicesBuilder;
        private readonly IRanges<long> recordRanges;

        public DatabaseConnection(Configuration configuration, IDatabase database, Func<IWorkspaceServices> servicesBuilder, Func<IRanges<long>> rangesFactory) : base(configuration, new IdGenerator())
        {
            this.Database = database;
            this.servicesBuilder = servicesBuilder;
            this.recordRanges = rangesFactory();

            this.recordsById = new ConcurrentDictionary<long, DatabaseRecord>();
        }

        public long UserId { get; set; }

        private IDatabase Database { get; }

        public IDatabaseServices DatabaseServices => this.Database.Services;

        public Database.Meta.IMetaPopulation MetaPopulation => this.Database.MetaPopulation;

        public ITransaction CreateTransaction()
        {
            var transaction = this.Database.CreateTransaction();
            var user = (IUser)transaction.Instantiate(this.UserId);
            transaction.Services.Get<IUserService>().User = user;
            return transaction;
        }

        internal void Sync(IEnumerable<IObject> objects, IAccessControl accessControl)
        {
            var stale = new List<(IObject Object, long Version, IAccessControlList Acl)>();
            foreach (var @object in objects)
            {
                var version = @object.Strategy.ObjectVersion;
                var acl = accessControl[@object];
                if (!this.recordsById.TryGetValue(@object.Id, out var record) || !record.Matches(version, acl))
                {
                    stale.Add((@object, version, acl));
                }
            }

            // Read the workspace roles of the records to rebuild per class, as the sync of the JSON API does, and not one
            // role of one object at a time.
            var prefetchPolicyByClass = this.DatabaseServices.Get<IPrefetchPolicyCache>().WorkspacePrefetchPolicyByClass(this.Configuration.Name);
            foreach (var objectsOfClass in stale.Select(v => v.Object).GroupBy(v => v.Strategy.Class))
            {
                if (prefetchPolicyByClass.TryGetValue(objectsOfClass.Key, out var prefetchPolicy))
                {
                    objectsOfClass.First().Strategy.Transaction.Prefetch(prefetchPolicy, objectsOfClass);
                }
            }

            foreach (var (@object, version, acl) in stale)
            {
                var id = @object.Id;
                var databaseClass = @object.Strategy.Class;
                var roleTypes = databaseClass.DatabaseRoleTypes.Where(v => v.RelationType.WorkspaceNames.Contains(this.Configuration.Name) && acl.CanRead(v));
                var workspaceClass = (IClass)this.Configuration.MetaPopulation.FindByTag(databaseClass.Tag);
                var roleByRoleType = roleTypes.ToDictionary(v => ((IRelationType)this.Configuration.MetaPopulation.FindByTag(v.RelationType.Tag)).RoleType, v => this.GetRole(@object, v));

                this.recordsById[id] = new DatabaseRecord(workspaceClass, id, version, roleByRoleType, acl.Grants, acl.Revocations);
            }
        }

        public override IWorkspace CreateWorkspace() => new Workspace(this, this.servicesBuilder(), this.recordRanges);

        public override Adapters.DatabaseRecord GetRecord(long id)
        {
            this.recordsById.TryGetValue(id, out var databaseObjects);
            return databaseObjects;
        }

        public override long GetPermission(IClass workspaceClass, IOperandType operandType, Operations operation)
        {
            var @class = (Database.Meta.IClass)this.Database.MetaPopulation.FindByTag(workspaceClass.Tag);
            var operandId = this.Database.MetaPopulation.FindByTag(operandType.OperandTag).Id;

            long permission;
            switch (operation)
            {
                case Operations.Read:
                    @class.ReadPermissionIdByRelationTypeId.TryGetValue(operandId, out permission);
                    break;
                case Operations.Write:
                    @class.WritePermissionIdByRelationTypeId.TryGetValue(operandId, out permission);
                    break;
                case Operations.Execute:
                    @class.ExecutePermissionIdByMethodTypeId.TryGetValue(operandId, out permission);
                    break;
                case Operations.Create:
                    throw new NotSupportedException("Create is not supported");
                default:
                    throw new ArgumentOutOfRangeException($"Unknown operation {operation}");
            }

            return permission;
        }

        private object GetRole(IObject @object, IRoleType roleType)
        {
            if (roleType.ObjectType.IsUnit)
            {
                return @object.Strategy.GetUnitRole(roleType);
            }

            if (roleType.IsOne)
            {
                return @object.Strategy.GetCompositeRole(roleType)?.Id;
            }

            return this.recordRanges.Load(@object.Strategy.GetCompositesRole<IObject>(roleType).Select(v => v.Id));
        }


    }
}
