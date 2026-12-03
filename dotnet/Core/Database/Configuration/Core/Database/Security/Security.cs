// <copyright file="IBarcodeGenerator.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Configuration
{
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using Database.Security;
    using Domain;
    using Ranges;
    using Services;
    using Class = Meta.Class;
    using MetaPopulation = Meta.MetaPopulation;
    using Revocation = Domain.Revocation;

    public class Security : ISecurity
    {
        private readonly long? populationEpoch;
        private readonly ConcurrentDictionary<long, IVersionedSecurityToken> databaseVersionedSecurityTokens;
        private readonly ConcurrentDictionary<long, IVersionedGrant> databaseVersionedGrants;
        private readonly ConcurrentDictionary<long, IVersionedRevocation> databaseVersionedRevocations;

        private readonly ConcurrentDictionaryByWorkspace<IVersionedSecurityToken> versionedSecurityTokensByWorkspace;
        private readonly ConcurrentDictionaryByWorkspace<IVersionedGrant> versionedGrantsByWorkspace;
        private readonly ConcurrentDictionaryByWorkspace<IVersionedRevocation> versionedRevocationsByWorkspace;

        private readonly Dictionary<string, HashSet<long>> permissionIdsByWorkspaceName;

        public Security(DatabaseServices databaseServices)
        {
            var database = databaseServices.Database;
            this.populationEpoch = (database as IPopulationEpoch)?.Epoch;
            var m = database.Services.Get<MetaPopulation>();
            var metaCache = databaseServices.Get<IMetaCache>();

            this.Ranges = databaseServices.Get<IRanges<long>>();

            this.databaseVersionedSecurityTokens = new ConcurrentDictionary<long, IVersionedSecurityToken>();
            this.databaseVersionedGrants = new ConcurrentDictionary<long, IVersionedGrant>();
            this.databaseVersionedRevocations = new ConcurrentDictionary<long, IVersionedRevocation>();

            this.versionedSecurityTokensByWorkspace = new ConcurrentDictionaryByWorkspace<IVersionedSecurityToken>();
            this.versionedGrantsByWorkspace = new ConcurrentDictionaryByWorkspace<IVersionedGrant>();
            this.versionedRevocationsByWorkspace = new ConcurrentDictionaryByWorkspace<IVersionedRevocation>();

            this.SecurityTokenPrefetchPolicy = new PrefetchPolicyBuilder()
                .WithRule(m.SecurityToken.Grants)
                .Build();

            this.GrantPrefetchPolicy = new PrefetchPolicyBuilder()
                .WithRule(m.Grant.EffectiveUsers)
                .WithRule(m.Grant.EffectivePermissions)
                .Build();

            this.RevocationPrefetchPolicy = new PrefetchPolicyBuilder()
                .WithRule(m.Revocation.DeniedPermissions)
                .Build();

            this.permissionIdsByWorkspaceName = m.WorkspaceNames
                .ToDictionary(v => v, v => new HashSet<long>(metaCache.GetWorkspaceClasses(v).SelectMany(w =>
                {
                    var @class = (Class)w;
                    var permissionIds = new HashSet<long>();
                    permissionIds.Add(@class.CreatePermissionId);

                    foreach (var relationType in @class.DatabaseRoleTypes.Select(v => v.RelationType).Where(w => w.WorkspaceNames.Contains(v)))
                    {
                        permissionIds.Add(@class.ReadPermissionIdByRelationTypeId[relationType.Id]);
                        permissionIds.Add(@class.WritePermissionIdByRelationTypeId[relationType.Id]);
                    }

                    foreach (var methodType in @class.MethodTypes.Where(w => w.WorkspaceNames.Contains(v)))
                    {
                        permissionIds.Add(@class.ExecutePermissionIdByMethodTypeId[methodType.Id]);
                    }

                    return permissionIds;
                })));
        }

        public PrefetchPolicy SecurityTokenPrefetchPolicy { get; }

        public PrefetchPolicy GrantPrefetchPolicy { get; }

        public PrefetchPolicy RevocationPrefetchPolicy { get; }

        public IRanges<long> Ranges { get; }

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, ISecurityToken[] securityTokens) =>
            this.GetVersionedGrants(transaction, user, securityTokens, this.databaseVersionedSecurityTokens, this.databaseVersionedGrants, null);

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, ISecurityToken[] securityTokens, string workspaceName) =>
            this.GetVersionedGrants(transaction, user, securityTokens, this.versionedSecurityTokensByWorkspace[workspaceName], this.versionedGrantsByWorkspace[workspaceName], workspaceName);

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, IGrant[] grants, string workspaceName)
        {
            if (grants.Any(v => v.Strategy.Transaction != transaction))
            {
                grants = transaction.Instantiate(grants).Cast<IGrant>().ToArray();
            }

            HashSet<long> uncommitted = null;
            foreach (var grant in grants)
            {
                if (!IsCommitted(grant))
                {
                    (uncommitted ??= new HashSet<long>()).Add(grant.Id);
                }
            }

            return this.GetVersionedGrants(transaction, user, grants.Select(v => new KeyValuePair<long, long>(v.Id, v.Strategy.ObjectVersion)), uncommitted, this.versionedGrantsByWorkspace[workspaceName], workspaceName);
        }

        public IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IUser user, IRevocation[] revocations) =>
            this.GetVersionedRevocations(transaction, revocations, this.databaseVersionedRevocations, null);

        public IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IUser user, IRevocation[] revocations, string workspaceName) =>
            this.GetVersionedRevocations(transaction, revocations, this.versionedRevocationsByWorkspace[workspaceName], workspaceName);

        // The caches hold what is committed for an object under its version. An object that the transaction created
        // or changed differs from that while its version stays the same. Its record is built from what the
        // transaction sees and is not kept, so that no other transaction gets it and a rollback leaves nothing behind.
        private static bool IsCommitted(IObject @object)
        {
            var strategy = @object.Strategy;
            return !strategy.IsNewInTransaction && !strategy.IsChangedInTransaction;
        }

        // A restore can reuse the same id and version for different permissions while an earlier transaction is still reading.
        private bool CanUseCache(ITransaction transaction) =>
            !this.populationEpoch.HasValue || (transaction is IPopulationEpoch population && population.Epoch == this.populationEpoch.Value);

        private static bool InWorkspace(Permission permission, string workspaceName, HashSet<long> workspacePermissionIds) =>
            workspacePermissionIds?.Contains(permission.Id) ?? permission.InWorkspace(workspaceName);

        private IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, ISecurityToken[] securityTokens, ConcurrentDictionary<long, IVersionedSecurityToken> securityTokenCache, ConcurrentDictionary<long, IVersionedGrant> grantCache, string workspaceName)
        {
            var versionedSecurityTokens = this.GetVersionedSecurityTokens(transaction, securityTokens, securityTokenCache, out var uncommittedGrants);
            return this.GetVersionedGrants(transaction, user, versionedSecurityTokens.SelectMany(v => v.VersionByGrant), uncommittedGrants, grantCache, workspaceName);
        }

        private List<IVersionedSecurityToken> GetVersionedSecurityTokens(ITransaction transaction, ISecurityToken[] securityTokens, ConcurrentDictionary<long, IVersionedSecurityToken> cache, out HashSet<long> uncommittedGrants)
        {
            uncommittedGrants = null;
            var canUseCache = this.CanUseCache(transaction);

            var versionedSecurityTokens = new List<IVersionedSecurityToken>(securityTokens.Length);

            List<ISecurityToken> missing = null;
            foreach (var securityToken in securityTokens)
            {
                if (canUseCache && IsCommitted(securityToken) && cache.TryGetValue(securityToken.Id, out var versionedSecurityToken) && versionedSecurityToken.Version == securityToken.Strategy.ObjectVersion)
                {
                    versionedSecurityTokens.Add(versionedSecurityToken);
                }
                else
                {
                    (missing ??= new List<ISecurityToken>(securityTokens.Length)).Add(securityToken);
                }
            }

            if (missing != null)
            {
                transaction.Prefetch(this.SecurityTokenPrefetchPolicy, missing);

                foreach (var securityToken in missing)
                {
                    var grants = securityToken.Grants;
                    foreach (var grant in grants)
                    {
                        if (!IsCommitted(grant))
                        {
                            (uncommittedGrants ??= new HashSet<long>()).Add(grant.Id);
                        }
                    }

                    var versionedSecurityToken = new VersionedSecurityToken(this.Ranges, securityToken.Id, securityToken.Strategy.ObjectVersion, grants.ToDictionary(v => v.Id, v => v.Strategy.ObjectVersion));
                    if (canUseCache && IsCommitted(securityToken))
                    {
                        cache[securityToken.Id] = versionedSecurityToken;
                    }

                    versionedSecurityTokens.Add(versionedSecurityToken);
                }
            }

            return versionedSecurityTokens;
        }

        // A derivation that changes the users or the permissions of a grant renews the stamp of its security tokens.
        // The grants of such a token are then read with it, which is where an uncommitted grant is found.
        private IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, IEnumerable<KeyValuePair<long, long>> grants, HashSet<long> uncommitted, ConcurrentDictionary<long, IVersionedGrant> cache, string workspaceName)
        {
            var canUseCache = this.CanUseCache(transaction);
            var workspacePermissionIds = workspaceName != null && canUseCache ? this.permissionIdsByWorkspaceName[workspaceName] : null;

            var grantIds = new List<long>();
            var versionedGrantById = new Dictionary<long, IVersionedGrant>();

            List<long> missingIds = null;
            foreach (var kvp in grants)
            {
                var grantId = kvp.Key;
                var grantVersion = kvp.Value;

                if (versionedGrantById.ContainsKey(grantId))
                {
                    continue;
                }

                grantIds.Add(grantId);

                if (canUseCache && uncommitted?.Contains(grantId) != true && cache.TryGetValue(grantId, out var versionedGrant) && versionedGrant.Version == grantVersion)
                {
                    versionedGrantById.Add(grantId, versionedGrant);
                }
                else
                {
                    versionedGrantById.Add(grantId, null);
                    (missingIds ??= new List<long>()).Add(grantId);
                }
            }

            if (missingIds != null)
            {
                transaction.Prefetch(this.GrantPrefetchPolicy, missingIds);

                foreach (var grant in transaction.Instantiate(missingIds).Cast<Grant>())
                {
                    var versionedGrant = this.CreateVersionedGrant(grant, workspaceName, workspacePermissionIds);
                    if (canUseCache && IsCommitted(grant))
                    {
                        cache[grant.Id] = versionedGrant;
                    }

                    versionedGrantById[grant.Id] = versionedGrant;
                }
            }

            var result = new List<IVersionedGrant>(grantIds.Count);
            foreach (var grantId in grantIds)
            {
                var versionedGrant = versionedGrantById[grantId];
                if (versionedGrant?.UserSet.Contains(user.Id) == true)
                {
                    result.Add(versionedGrant);
                }
            }

            return result.ToArray();
        }

        private VersionedGrant CreateVersionedGrant(Grant grant, string workspaceName, HashSet<long> workspacePermissionIds)
        {
            IEnumerable<Permission> permissions = grant.EffectivePermissions;
            if (workspaceName != null)
            {
                permissions = permissions.Where(v => InWorkspace(v, workspaceName, workspacePermissionIds));
            }

            return new VersionedGrant(this.Ranges, grant.Id, grant.Strategy.ObjectVersion, new HashSet<long>(grant.EffectiveUsers.Select(v => v.Id)), permissions.Select(v => v.Id));
        }

        private IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IRevocation[] revocations, ConcurrentDictionary<long, IVersionedRevocation> cache, string workspaceName)
        {
            if (revocations.Length == 0)
            {
                return System.Array.Empty<IVersionedRevocation>();
            }

            var canUseCache = this.CanUseCache(transaction);
            var result = new IVersionedRevocation[revocations.Length];

            List<IRevocation> missing = null;
            for (var i = 0; i < revocations.Length; i++)
            {
                var revocation = revocations[i];
                if (canUseCache && IsCommitted(revocation) && cache.TryGetValue(revocation.Id, out var versionedRevocation) && versionedRevocation.Version == revocation.Strategy.ObjectVersion)
                {
                    result[i] = versionedRevocation;
                }
                else
                {
                    (missing ??= new List<IRevocation>(revocations.Length)).Add(revocation);
                }
            }

            if (missing != null)
            {
                transaction.Prefetch(this.RevocationPrefetchPolicy, missing);

                var workspacePermissionIds = workspaceName != null && canUseCache ? this.permissionIdsByWorkspaceName[workspaceName] : null;

                for (var i = 0; i < revocations.Length; i++)
                {
                    if (result[i] != null)
                    {
                        continue;
                    }

                    var revocation = (Revocation)revocations[i];

                    var permissionIds = new List<long>();
                    foreach (var permission in revocation.DeniedPermissions)
                    {
                        // A derivation refuses such a revocation. One that a database still holds is refused here,
                        // every time, because it is never kept.
                        var error = RevocationDeniedPermissionsRule.PermissionError(permission.Operation);
                        if (error != null)
                        {
                            throw new System.InvalidOperationException($"Revocation {revocation.Id} is invalid. {error}");
                        }

                        if (workspaceName == null || InWorkspace(permission, workspaceName, workspacePermissionIds))
                        {
                            permissionIds.Add(permission.Id);
                        }
                    }

                    var versionedRevocation = new VersionedRevocation(this.Ranges, revocation.Id, revocation.Strategy.ObjectVersion, permissionIds);
                    if (canUseCache && IsCommitted(revocation))
                    {
                        cache[revocation.Id] = versionedRevocation;
                    }

                    result[i] = versionedRevocation;
                }
            }

            return result;
        }
    }
}
