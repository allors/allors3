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

        // A missing entry in a pulled record means the role was withheld, even when its stored value is null.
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
            return count == (otherRoles?.Count ?? 0) && (count == 0 || this.roleByRoleType.Keys.All(otherRoles.ContainsKey));
        }

        protected override Adapters.DatabaseRecord WithAccessFrom(Adapters.DatabaseRecord current)
        {
            var incoming = (DatabaseRecord)current;
            var readableRoles = this.roleByRoleType.Where(v => incoming.roleByRoleType.ContainsKey(v.Key)).ToDictionary();
            return new DatabaseRecord(this.Class, this.Id, this.Version, readableRoles, incoming.grants, incoming.revocations);
        }
    }
}
