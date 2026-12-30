// <copyright file="DatabaseOriginState.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters
{
    using System.Collections.Generic;
    using Meta;

    public abstract class DatabaseOriginState : RecordBasedOriginState
    {
        private DatabaseRecord baselineBeforeConflict;

        protected DatabaseOriginState(DatabaseRecord record)
        {
            this.DatabaseRecord = record;
            this.PreviousRecord = this.DatabaseRecord;
            this.IsPushed = false;
        }

        public long Version => this.DatabaseRecord?.Version ?? Allors.Version.WorkspaceInitial;

        private bool IsVersionInitial => this.Version == Allors.Version.WorkspaceInitial.Value;

        protected override IEnumerable<IRoleType> RoleTypes => this.Class.DatabaseOriginRoleTypes;

        protected bool ExistRecord => this.Record != null;

        protected override IRecord Record => this.DatabaseRecord;

        protected override IRecord MergeBaseline => this.baselineBeforeConflict ?? this.DatabaseRecord;

        protected DatabaseRecord DatabaseRecord { get; private set; }

        private bool IsPushed { get; set; }

        public bool CanRead(IRoleType roleType)
        {
            if (!this.ExistRecord)
            {
                return true;
            }

            if (this.IsVersionInitial)
            {
                // TODO: Security
                return true;
            }

            var permission = this.Session.Workspace.DatabaseConnection.GetPermission(this.Class, roleType, Operations.Read);
            return this.DatabaseRecord.IsPermitted(permission);
        }

        public bool CanWrite(IRoleType roleType)
        {
            if (this.IsVersionInitial)
            {
                return !this.IsPushed;
            }

            if (this.IsPushed)
            {
                return false;
            }

            if (!this.ExistRecord)
            {
                return true;
            }

            var permission = this.Session.Workspace.DatabaseConnection.GetPermission(this.Class, roleType, Operations.Write);
            return this.DatabaseRecord.IsPermitted(permission);
        }

        public bool CanExecute(IMethodType methodType)
        {
            if (!this.ExistRecord)
            {
                return true;
            }

            if (this.IsVersionInitial)
            {
                // TODO: Security
                return true;
            }

            var permission = this.Session.Workspace.DatabaseConnection.GetPermission(this.Class, methodType, Operations.Execute);
            return this.DatabaseRecord.IsPermitted(permission);
        }

        public void OnPushed() => this.IsPushed = true;

        public void OnPulled(IPullResultInternals pull)
        {
            var newRecord = this.Session.Workspace.DatabaseConnection.GetRecord(this.Id);

            if (!this.IsPushed)
            {
                // Permissions can change which roles are visible without changing the object's data.
                if (this.DatabaseRecord?.Version != newRecord?.Version && !this.CanMerge(newRecord))
                {
                    // Keep the original data for conflict detection on retries and apply the current access rights.
                    this.baselineBeforeConflict ??= this.DatabaseRecord;
                    this.DatabaseRecord = this.WithCurrentAccess(this.baselineBeforeConflict, newRecord, pull);
                    pull.AddMergeError(this.Strategy.Object);
                    return;
                }
            }
            else
            {
                this.Reset();
                this.IsPushed = false;
            }

            this.baselineBeforeConflict = null;
            this.DatabaseRecord = newRecord;
        }

        protected virtual DatabaseRecord WithCurrentAccess(DatabaseRecord original, DatabaseRecord current, IPullResultInternals pull) => original?.WithAccessFrom(current);

        protected override void OnChange()
        {
            // Queue the object before the session raises OnChange: a handler can reset it.
            this.Session.PushToDatabaseTracker.OnChanged(this);
            this.Session.ChangeSetTracker.OnDatabaseChanged(this);
        }
    }
}
