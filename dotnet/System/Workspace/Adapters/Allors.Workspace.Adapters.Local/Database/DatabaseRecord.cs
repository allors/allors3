// <copyright file="DatabaseRecord.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters.Local
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Database.Domain;
    using Database.Security;
    using Meta;
    using Ranges;

    public class DatabaseRecord : Adapters.DatabaseRecord
    {
        private readonly IVersionedGrant[] grants = Array.Empty<IVersionedGrant>();
        private readonly IVersionedRevocation[] revocations = Array.Empty<IVersionedRevocation>();

        private readonly Dictionary<IRoleType, object> roleByRoleType;

        internal DatabaseRecord(IClass @class, long id)
            : base(@class, id, 0)
        {
        }

        internal DatabaseRecord(IClass @class, long id, long version, Dictionary<IRoleType, object> roleByRoleType, IVersionedGrant[] grants, IVersionedRevocation[] revocations)
            : base(@class, id, version)
        {
            this.roleByRoleType = roleByRoleType;
            this.grants = grants ?? Array.Empty<IVersionedGrant>();
            this.revocations = revocations ?? Array.Empty<IVersionedRevocation>();
        }

        // The ACL shares each versioned grant and revocation until its permissions change.
        internal bool Matches(long version, IAccessControlList acl) =>
            this.Version == version &&
            this.grants.SequenceEqual(acl.Grants ?? Array.Empty<IVersionedGrant>(), ReferenceEqualityComparer.Instance) &&
            this.revocations.SequenceEqual(acl.Revocations ?? Array.Empty<IVersionedRevocation>(), ReferenceEqualityComparer.Instance);

        // A record holds an entry for each role that the user may read, also when its value is null.
        protected override bool IsRoleKnown(IRoleType roleType) => this.roleByRoleType == null || this.roleByRoleType.ContainsKey(roleType);

        public override object GetRole(IRoleType roleType)
        {
            if (this.roleByRoleType == null)
            {
                return null;
            }

            this.roleByRoleType.TryGetValue(roleType, out var role);
            return role;
        }

        public override bool IsPermitted(long permission) =>
            this.grants.Any(v => v.PermissionSet.Contains(permission)) && !this.revocations.Any(v => v.PermissionSet.Contains(permission));

        protected override bool HasSameReadableRoles(Adapters.DatabaseRecord other)
        {
            var otherRoles = ((DatabaseRecord)other).roleByRoleType;
            var count = this.roleByRoleType?.Count ?? 0;
            if (count != (otherRoles?.Count ?? 0))
            {
                return false;
            }

            if (count == 0)
            {
                return true;
            }

            // The record kept at a merge conflict leaves out the objects that the pull does not include, at the same version.
            foreach (var (role, previous) in this.roleByRoleType)
            {
                if (!otherRoles.TryGetValue(role, out var current))
                {
                    return false;
                }

                if (role.ObjectType.IsComposite && !(previous is IRange<long> members
                    ? members.Equals((IRange<long>)current)
                    : Equals(previous, current)))
                {
                    return false;
                }
            }

            return true;
        }

        protected override Adapters.DatabaseRecord WithAccessFrom(Adapters.DatabaseRecord current) => this.WithAccessFrom((DatabaseRecord)current, null, null);

        internal DatabaseRecord WithAccessFrom(DatabaseRecord incoming, Pull pull, IRanges<long> ranges)
        {
            var readableRoles = this.roleByRoleType.Where(v => incoming.roleByRoleType.ContainsKey(v.Key)).ToDictionary();
            if (pull != null)
            {
                // The baseline can hold objects that were never loaded by the current pull.
                var composites = readableRoles.Where(v => v.Key.ObjectType.IsComposite && v.Value != null).ToArray();
                var ids = composites.SelectMany(v => v.Value is long id ? Enumerable.Repeat(id, 1) : (IRange<long>)v.Value);
                var included = pull.IncludedIds(ids.Distinct());

                foreach (var (role, value) in composites)
                {
                    readableRoles[role] = value is long id
                        ? (included.Contains(id) ? value : null)
                        : ranges.Load(((IRange<long>)value).Where(included.Contains));
                }
            }

            return new DatabaseRecord(this.Class, this.Id, this.Version, readableRoles, incoming.grants, incoming.revocations);
        }
    }
}
