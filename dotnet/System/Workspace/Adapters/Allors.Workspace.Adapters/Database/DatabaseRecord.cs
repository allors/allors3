// <copyright file="DatabaseRecord.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters
{
    using Meta;

    public abstract class DatabaseRecord : IRecord
    {
        protected DatabaseRecord(IClass @class, long id, long version)
        {
            this.Class = @class;
            this.Id = id;
            this.Version = version;
        }

        public IClass Class { get; }

        public long Id { get; }

        public long Version { get; }

        // False when the record leaves the role out because the user may not read it.
        protected internal virtual bool IsRoleKnown(IRoleType roleType) => true;

        public abstract object GetRole(IRoleType roleType);

        public abstract bool IsPermitted(long permission);

        protected internal virtual bool HasSameReadableRoles(DatabaseRecord other) => true;

        protected internal virtual DatabaseRecord WithAccessFrom(DatabaseRecord current) => this;
    }
}
