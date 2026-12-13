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

        // A role leaves out an object that include does not accept, as a sync of the JSON API does.
        internal void Sync(IEnumerable<IObject> objects, IAccessControl accessControl, Func<IObject, bool> include, Action<IEnumerable<IObject>> prefetchSecurityForInclude)
        {
            var canHoldMaskedObjects = new Dictionary<Database.Meta.IClass, bool>();
            var stale = new List<(IObject Object, long Version, IAccessControlList Acl)>();
            foreach (var @object in objects)
            {
                var version = @object.Strategy.ObjectVersion;
                var acl = accessControl[@object];
                var databaseClass = @object.Strategy.Class;
                if (this.recordsById.TryGetValue(@object.Id, out var record) && record.Matches(version, acl))
                {
                    // A change to a related object's mask permission leaves the holder's version and ACL unchanged.
                    if (!canHoldMaskedObjects.TryGetValue(databaseClass, out var checkMasks))
                    {
                        checkMasks = databaseClass.DatabaseRoleTypes.Any(role =>
                            role.RelationType.WorkspaceNames.Contains(this.Configuration.Name) &&
                            role.ObjectType is Database.Meta.IComposite composite && composite.Classes.Any(accessControl.HasMask));
                        canHoldMaskedObjects.Add(databaseClass, checkMasks);
                    }

                    if (!checkMasks)
                    {
                        continue;
                    }
                }

                stale.Add((@object, version, acl));
            }

            foreach (var objectsOfClass in stale.GroupBy(v => v.Object.Strategy.Class))
            {
                var databaseClass = objectsOfClass.Key;
                var workspaceClass = (IClass)this.Configuration.MetaPopulation.FindByTag(databaseClass.Tag);
                var valuesByObject = objectsOfClass.ToDictionary(v => v.Object, _ => new Dictionary<Meta.IRoleType, object>());
                var workspaceRoles = databaseClass.DatabaseRoleTypes.Where(v => v.RelationType.WorkspaceNames.Contains(this.Configuration.Name));

                // Prefetch roles together when the user can read them on the same objects.
                var rolesByHolders = workspaceRoles.GroupBy(
                    role => objectsOfClass.Where(v => v.Acl.CanRead(role)).Select(v => v.Object).ToHashSet(),
                    HashSet<IObject>.CreateSetComparer());
                foreach (var batch in rolesByHolders)
                {
                    var holders = batch.Key;
                    if (holders.Count == 0)
                    {
                        continue;
                    }

                    var roles = batch.ToArray();
                    holders.First().Strategy.Transaction.Prefetch(roles, holders);

                    // Include checks an object of a class with a mask on its security: read it for all of them at once.
                    prefetchSecurityForInclude(roles
                        .Where(role => role.ObjectType is Database.Meta.IComposite composite && composite.Classes.Any(accessControl.HasMask))
                        .SelectMany(role => holders.SelectMany(holder => role.IsOne
                            ? new[] { holder.Strategy.GetCompositeRole(role) }.Where(v => v != null)
                            : holder.Strategy.GetCompositesRole<IObject>(role))));

                    foreach (var role in roles)
                    {
                        var workspaceRole = ((IRelationType)this.Configuration.MetaPopulation.FindByTag(role.RelationType.Tag)).RoleType;
                        foreach (var holder in holders)
                        {
                            valuesByObject[holder].Add(workspaceRole, this.GetRole(holder, role, include));
                        }
                    }
                }

                foreach (var (@object, version, acl) in objectsOfClass)
                {
                    var id = @object.Id;
                    this.recordsById[id] = new DatabaseRecord(workspaceClass, id, version, valuesByObject[@object], acl.Grants, acl.Revocations);
                }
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

        private object GetRole(IObject @object, IRoleType roleType, Func<IObject, bool> include)
        {
            if (roleType.ObjectType.IsUnit)
            {
                return @object.Strategy.GetUnitRole(roleType);
            }

            if (roleType.IsOne)
            {
                var role = @object.Strategy.GetCompositeRole(roleType);
                return role != null && include(role) ? role.Id : (long?)null;
            }

            return this.recordRanges.Load(@object.Strategy.GetCompositesRole<IObject>(roleType).Where(include).Select(v => v.Id));
        }


    }
}
