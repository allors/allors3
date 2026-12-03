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

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, ISecurityToken[] securityTokens)
        {
            var result = new Dictionary<long, IVersionedGrant>();

            var versionedSecurityTokens = this.GetVersionedSecurityTokens(transaction, securityTokens);

            ISet<long> missingGrantIds = null;
            foreach (var kvp in versionedSecurityTokens.SelectMany(v => v.VersionByGrant))
            {
                var grantId = kvp.Key;
                var grantVersion = kvp.Value;

                if (result.ContainsKey(grantId) || missingGrantIds?.Contains(grantId) == true)
                {
                    continue;
                }

                if (this.databaseVersionedGrants.TryGetValue(grantId, out var versionedGrant) && versionedGrant.Version == grantVersion)
                {
                    if (versionedGrant.UserSet.Contains(user.Id))
                    {
                        result.Add(versionedGrant.Id, versionedGrant);
                    }
                }
                else
                {
                    missingGrantIds ??= new HashSet<long>();
                    missingGrantIds.Add(grantId);
                }
            }

            if (missingGrantIds != null)
            {
                transaction.Prefetch(this.GrantPrefetchPolicy, missingGrantIds);
                var missing = transaction.Instantiate(missingGrantIds).Cast<Grant>();

                foreach (var grant in missing)
                {
                    var versionedGrant = new VersionedGrant(this.Ranges, grant.Id, grant.Strategy.ObjectVersion, new HashSet<long>(grant.EffectiveUsers.Select(v => v.Id)), grant.EffectivePermissions.Select(v => v.Id));
                    this.databaseVersionedGrants[grant.Id] = versionedGrant;
                    if (versionedGrant.UserSet.Contains(user.Id))
                    {
                        result.Add(versionedGrant.Id, versionedGrant);
                    }
                }
            }

            return result.Values.ToArray();
        }

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, ISecurityToken[] securityTokens, string workspaceName)
        {
            var versionedSecurityTokens = this.GetVersionedSecurityTokens(transaction, user, securityTokens, workspaceName);
            return this.GetVersionedGrants(transaction, user, versionedSecurityTokens.SelectMany(v => v.VersionByGrant), workspaceName);
        }

        public IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, IGrant[] grants, string workspaceName) => this.GetVersionedGrants(transaction, user, grants.Select(v => new KeyValuePair<long, long>(v.Id, v.Strategy.ObjectVersion)), workspaceName);

        public IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IUser user, IRevocation[] revocations) =>
            this.GetVersionedRevocations(transaction, revocations, this.databaseVersionedRevocations, null);

        public IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IUser user, IRevocation[] revocations, string workspaceName) =>
            this.GetVersionedRevocations(transaction, revocations, this.versionedRevocationsByWorkspace[workspaceName], workspaceName);

        private IVersionedRevocation[] GetVersionedRevocations(ITransaction transaction, IRevocation[] revocations, ConcurrentDictionary<long, IVersionedRevocation> cache, string workspaceName)
        {
            if (revocations.Length == 0)
            {
                return System.Array.Empty<IVersionedRevocation>();
            }

            transaction.Prefetch(this.RevocationPrefetchPolicy, revocations);
            var workspacePermissionIds = workspaceName == null ? null : this.permissionIdsByWorkspaceName[workspaceName];
            var result = new Dictionary<long, IVersionedRevocation>();
            foreach (Revocation revocation in revocations)
            {
                var permissionIds = new List<long>();
                foreach (var permission in revocation.DeniedPermissions)
                {
                    var error = RevocationDeniedPermissionsRule.PermissionError(permission.Operation);
                    if (error != null)
                    {
                        throw new System.InvalidOperationException($"Revocation {revocation.Id} is invalid. {error}");
                    }

                    if (workspacePermissionIds == null || workspacePermissionIds.Contains(permission.Id))
                    {
                        permissionIds.Add(permission.Id);
                    }
                }

                // Transactions can see different permissions at the same committed object version.
                var version = revocation.Strategy.ObjectVersion;
                if (!cache.TryGetValue(revocation.Id, out var cached) || cached.Version != version || !cached.PermissionSet.SetEquals(permissionIds))
                {
                    cached = new VersionedRevocation(this.Ranges, revocation.Id, version, permissionIds);
                    cache[revocation.Id] = cached;
                }

                result.Add(revocation.Id, cached);
            }

            return result.Values.ToArray();
        }

        private IList<IVersionedSecurityToken> GetVersionedSecurityTokens(ITransaction transaction, ISecurityToken[] securityTokens)
        {
            var versionedSecurityTokens = new List<IVersionedSecurityToken>(securityTokens.Length);

            IList<ISecurityToken> missing = null;
            foreach (var securityToken in securityTokens)
            {
                if (this.databaseVersionedSecurityTokens.TryGetValue(securityToken.Strategy.ObjectId, out var versionedSecurityToken) && versionedSecurityToken.Version == securityToken.Strategy.ObjectVersion)
                {
                    versionedSecurityTokens.Add(versionedSecurityToken);
                }
                else
                {
                    missing ??= new List<ISecurityToken>(securityTokens.Length);
                    missing.Add(securityToken);
                }
            }

            if (missing != null)
            {
                transaction.Prefetch(this.SecurityTokenPrefetchPolicy, missing);

                foreach (var securityToken in missing)
                {
                    var versionedSecurityToken = new VersionedSecurityToken(this.Ranges, securityToken.Id, securityToken.Strategy.ObjectVersion, securityToken.Grants.ToDictionary(v => v.Id, v => v.Strategy.ObjectVersion));
                    this.databaseVersionedSecurityTokens[securityToken.Id] = versionedSecurityToken;
                    versionedSecurityTokens.Add(versionedSecurityToken);
                }
            }

            return versionedSecurityTokens;
        }

        private IList<IVersionedSecurityToken> GetVersionedSecurityTokens(ITransaction transaction, IUser user, ISecurityToken[] securityTokens, string workspaceName)
        {
            var result = new List<IVersionedSecurityToken>(securityTokens.Length);

            var versionedSecurityTokens = this.versionedSecurityTokensByWorkspace[workspaceName];

            IList<ISecurityToken> missing = null;
            foreach (var securityToken in securityTokens)
            {
                if (versionedSecurityTokens.TryGetValue(securityToken.Strategy.ObjectId, out var versionedSecurityToken) && versionedSecurityToken.Version == securityToken.Strategy.ObjectVersion)
                {
                    result.Add(versionedSecurityToken);
                }
                else
                {
                    missing ??= new List<ISecurityToken>(securityTokens.Length);
                    missing.Add(securityToken);
                }
            }

            if (missing != null)
            {
                transaction.Prefetch(this.SecurityTokenPrefetchPolicy, missing);

                foreach (var securityToken in missing)
                {
                    var versionedSecurityToken = new VersionedSecurityToken(this.Ranges, securityToken.Id, securityToken.Strategy.ObjectVersion, securityToken.Grants.ToDictionary(v => v.Id, v => v.Strategy.ObjectVersion));
                    versionedSecurityTokens[securityToken.Strategy.ObjectId] = versionedSecurityToken;
                    result.Add(versionedSecurityToken);
                }
            }

            return result;
        }

        private IVersionedGrant[] GetVersionedGrants(ITransaction transaction, IUser user, IEnumerable<KeyValuePair<long, long>> grants, string workspaceName)
        {
            var result = new List<IVersionedGrant>();

            var versionedGrantById = this.versionedGrantsByWorkspace[workspaceName];

            IList<long> missingIds = null;
            foreach (var kvp in grants)
            {
                var grantId = kvp.Key;
                var grantVersion = kvp.Value;

                if (versionedGrantById.TryGetValue(grantId, out var versionedGrant) && versionedGrant.Version == grantVersion)
                {
                    if (versionedGrant.UserSet.Contains(user.Id))
                    {
                        result.Add(versionedGrant);
                    }
                }
                else
                {
                    missingIds ??= new List<long>();
                    missingIds.Add(grantId);
                }
            }

            if (missingIds != null)
            {
                transaction.Prefetch(this.GrantPrefetchPolicy, missingIds);
                var missing = transaction.Instantiate(missingIds).Cast<Grant>();

                var workspacePermissionIds = this.permissionIdsByWorkspaceName[workspaceName];

                foreach (var grant in missing)
                {
                    var versionedGrant = new VersionedGrant(this.Ranges, grant.Id, grant.Strategy.ObjectVersion, new HashSet<long>(grant.EffectiveUsers.Select(v => v.Id)), grant.EffectivePermissions.Where(v => workspacePermissionIds.Contains(v.Id)).Select(v => v.Id));
                    versionedGrantById[grant.Id] = versionedGrant;
                    if (versionedGrant.UserSet.Contains(user.Id))
                    {
                        result.Add(versionedGrant);
                    }
                }
            }

            return result.ToArray();
        }
    }
}
