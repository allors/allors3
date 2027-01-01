// <copyright file="RecordBasedOriginState.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Meta;
    using Ranges;

    public abstract class RecordBasedOriginState
    {
        public abstract Strategy Strategy { get; }

        protected bool HasChanges => this.Record == null || this.ChangedRoleByRelationType?.Count > 0;

        protected abstract IEnumerable<IRoleType> RoleTypes { get; }

        protected abstract IRecord Record { get; }

        protected virtual IRecord MergeBaseline => this.Record;

        protected IRecord PreviousRecord { get; set; }

        public Dictionary<IRelationType, object> ChangedRoleByRelationType { get; private set; }

        // The values of a successful push. The session shows them until a pull brings the record that holds them.
        private Dictionary<IRelationType, object> PushedRoleByRelationType { get; set; }

        // The Local adapter pushes collection edits relative to the members visible when the edit began.
        protected virtual bool TrackOriginalCollections => false;

        protected Dictionary<IRelationType, object> OriginalCollections { get; private set; }

        private Dictionary<IRelationType, object> PreviousChangedRoleByRelationType { get; set; }

        private Dictionary<IRelationType, object> PushedBeforePull { get; set; }

        private bool CheckpointIncludesCurrentEdits { get; set; }

        public object GetUnitRole(IRoleType roleType)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var role))
            {
                return role;
            }

            return this.Record?.GetRole(roleType);
        }

        public void SetUnitRole(IRoleType roleType, object role) => this.SetChangedRole(roleType, role);

        public Strategy GetCompositeRole(IRoleType roleType)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return (Strategy)changedRole;
            }

            var role = this.Record?.GetRole(roleType);

            if (role == null)
            {
                return null;
            }

            var strategy = this.Session.GetStrategy((long)role);
            this.AssertStrategy(strategy);
            return strategy;
        }

        public void SetCompositeRole(IRoleType roleType, Strategy role)
        {
            if (this.SameCompositeRole(roleType, role))
            {
                return;
            }

            var associationType = roleType.AssociationType;
            if (associationType.IsOne && role != null)
            {
                var previousAssociation = this.Session.GetCompositeAssociation(role, associationType);
                this.SetChangedRole(roleType, role);
                if (associationType.IsOne && previousAssociation != null)
                {
                    // OneToOne
                    previousAssociation.SetRole(roleType, null);
                }
            }
            else
            {
                this.SetChangedRole(roleType, role);
            }
        }

        public IRange<Strategy> GetCompositesRole(IRoleType roleType)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return (IRange<Strategy>)changedRole;
            }

            var role = (IRange<long>)this.Record?.GetRole(roleType);

            if (role == null)
            {
                return EmptyRange<Strategy>.Instance;
            }

            // A strategy keeps its original comparison key when a push assigns its database ID.
            return this.Ranges.Import(role.Select(v =>
            {
                var strategy = this.Session.GetStrategy(v);
                this.AssertStrategy(strategy);
                return strategy;
            }));
        }

        public void AddCompositesRole(IRoleType roleType, Strategy roleToAdd)
        {
            var role = this.GetCompositesRole(roleType);

            if (role.Contains(roleToAdd))
            {
                return;
            }

            if (roleType.AssociationType.IsOne)
            {
                var previousAssociation = this.Session.GetCompositeAssociation(roleToAdd, roleType.AssociationType);
                previousAssociation?.RemoveCompositesRole(roleType, roleToAdd.Object);
            }

            this.SetChangedRole(roleType, this.Ranges.Add(role, roleToAdd));
        }

        public void RemoveCompositesRole(IRoleType roleType, Strategy roleToRemove)
        {
            var role = this.GetCompositesRole(roleType);

            if (!role.Contains(roleToRemove))
            {
                return;
            }

            role = this.Ranges.Remove(role, roleToRemove);
            this.SetChangedRole(roleType, role);
        }

        public void SetCompositesRole(IRoleType roleType, IRange<Strategy> role)
        {
            if (this.SameCompositesRole(roleType, role))
            {
                return;
            }

            if (roleType.AssociationType.IsOne)
            {
                var previousRole = this.GetCompositesRoleIfInstantiated(roleType);
                var addedRoles = this.Ranges.Except(role, previousRole);

                // Read all previous collections before changing any of them. A member may be missing from the session.
                var previousCollections = addedRoles
                    .Select(v => this.Session.GetCompositeAssociation(v, roleType.AssociationType))
                    .Where(v => v?.CanWrite(roleType) == true)
                    .Select(v => v.DatabaseOriginState)
                    .Distinct()
                    .ToDictionary(v => v, v => v.GetCompositesRole(roleType));

                foreach (var kvp in previousCollections)
                {
                    kvp.Key.SetChangedRole(roleType, this.Ranges.Except(kvp.Value, addedRoles));
                }
            }

            this.SetChangedRole(roleType, role);
        }

        public void Checkpoint(ChangeSet changeSet)
        {
            var changes = this.SessionRoles();

            // A pull replaces the record: by a new version, by the same version with other readable roles, or by the first record of a pushed object.
            var recordChanged = this.PreviousRecord != this.Record;
            var sameVersion = recordChanged && this.PreviousRecord?.Version == this.Record?.Version;
            var sameVisibility = sameVersion && this.PreviousRecord is DatabaseRecord previousRecord && this.Record is DatabaseRecord currentRecord &&
                previousRecord.HasSameReadableRoles(currentRecord);
            var roleTypes = recordChanged
                ? this.RoleTypes
                : changes?.Keys.Select(v => v.RoleType) ?? Enumerable.Empty<IRoleType>();

            foreach (var roleType in roleTypes)
            {
                // At the same version a role without a pending edit changes only when what the user may read of it changes.
                if (sameVersion && (roleType.ObjectType.IsUnit || sameVisibility) &&
                    IsRoleKnown(this.PreviousRecord, roleType) == IsRoleKnown(this.Record, roleType) && changes?.ContainsKey(roleType.RelationType) != true &&
                    this.PreviousChangedRoleByRelationType?.ContainsKey(roleType.RelationType) != true)
                {
                    continue;
                }

                var previous = this.VisibleRole(this.PreviousRecord, this.PreviousChangedRoleByRelationType, roleType);
                var current = this.VisibleRole(this.Record, changes, roleType);
                changeSet.DiffRole(this.Strategy, roleType, current, previous);
            }

            this.PreviousRecord = this.Record;
            this.PreviousChangedRoleByRelationType = changes;
            this.PushedBeforePull = null;
            this.CheckpointIncludesCurrentEdits = this.ChangedRoleByRelationType != null;
        }

        protected virtual bool IsReadable(IRecord record, IRoleType roleType) => true;

        // The value that the session shows for a role: a pending edit or a pushed value when the role is readable, otherwise the record.
        private object VisibleRole(IRecord record, Dictionary<IRelationType, object> changes, IRoleType roleType)
        {
            if (changes != null && changes.TryGetValue(roleType.RelationType, out var value))
            {
                return this.IsReadable(record, roleType) ? value : null;
            }

            return record?.GetRole(roleType);
        }

        public void Diff(IList<IDiff> diffs)
        {
            if (this.ChangedRoleByRelationType == null)
            {
                return;
            }

            var ranges = this.Session.Workspace.RecordRanges;

            foreach (var kvp in this.ChangedRoleByRelationType)
            {
                var relationType = kvp.Key;
                var roleType = relationType.RoleType;

                var changed = kvp.Value;
                var original = this.PushedRoleByRelationType != null && this.PushedRoleByRelationType.TryGetValue(relationType, out var pushed)
                    ? pushed
                    : this.Record?.GetRole(roleType);

                if (roleType.ObjectType.IsUnit)
                {
                    diffs.Add(new UnitDiff(relationType, this.Strategy)
                    {
                        OriginalRole = original,
                        ChangedRole = changed,
                    });
                }
                else if (roleType.IsOne)
                {
                    diffs.Add(new CompositeDiff(relationType, this.Strategy)
                    {
                        OriginalRole = original is long id ? this.Session.GetStrategy(id) : (Strategy)original,
                        ChangedRole = (Strategy)changed,
                    });
                }
                else
                {
                    diffs.Add(new CompositesDiff(relationType, this.Strategy)
                    {
                        OriginalRoles = original is IRange<Strategy> strategies
                            ? strategies.Save() ?? Array.Empty<Strategy>()
                            : ranges.Ensure(original).Select(v => this.Session.GetStrategy(v)).ToArray(),
                        ChangedRoles = ((IRange<Strategy>)changed).Save() ?? Array.Empty<Strategy>(),
                    });
                }
            }
        }

        public bool CanMerge(IRecord newRecord)
        {
            if (this.ChangedRoleByRelationType == null)
            {
                return true;
            }

            var ranges = this.Session.Workspace.RecordRanges;
            var baseline = this.MergeBaseline;

            foreach (var kvp in this.ChangedRoleByRelationType)
            {
                var relationType = kvp.Key;
                var roleType = relationType.RoleType;

                // A role that a record leaves out cannot be compared, so a new version conflicts with its pending edit.
                if (!IsRoleKnown(baseline, roleType) || !IsRoleKnown(newRecord, roleType))
                {
                    return false;
                }

                var original = baseline?.GetRole(roleType);
                var newOriginal = newRecord?.GetRole(roleType);

                if (roleType.ObjectType.IsUnit)
                {
                    if (!SameValue(original, newOriginal))
                    {
                        return false;
                    }
                }
                else if (roleType.IsOne)
                {
                    if (!Equals(original, newOriginal))
                    {
                        return false;
                    }
                }
                else if (!ranges.Ensure(original).Equals(ranges.Ensure(newOriginal)))
                {
                    return false;
                }
            }

            return true;
        }

        public bool HashChanges() => this.ChangedRoleByRelationType != null;

        public void Reset()
        {
            // Discard the edits seen at the last checkpoint, keeping any changes brought by a pull and the values of a push.
            if (this.CheckpointIncludesCurrentEdits)
            {
                this.PreviousChangedRoleByRelationType = this.PushedRoleByRelationType ?? this.PushedBeforePull;
            }

            this.ClearEdits();
        }

        // Only the values sent in this request have reached the database.
        protected void MoveEditsToPushed(Dictionary<IRelationType, object> submitted)
        {
            if (submitted == null)
            {
                return;
            }

            this.PushedRoleByRelationType = submitted;
            var edits = this.ChangedRoleByRelationType;
            if (edits == null || edits == submitted)
            {
                this.ClearEdits();
                return;
            }

            foreach (var kvp in submitted)
            {
                if (edits.TryGetValue(kvp.Key, out var current) && SameValue(current, kvp.Value))
                {
                    edits.Remove(kvp.Key);
                }
            }

            if (edits.Count == 0)
            {
                this.ClearEdits();
            }
        }

        protected void DiscardPushed()
        {
            // A reset before the next checkpoint must still compare the pull with the values under the later edits.
            if (this.CheckpointIncludesCurrentEdits)
            {
                this.PushedBeforePull = this.PushedRoleByRelationType;
            }

            this.PushedRoleByRelationType = null;
        }

        private void ClearEdits()
        {
            this.ChangedRoleByRelationType = null;
            this.OriginalCollections = null;
            this.CheckpointIncludesCurrentEdits = false;
        }

        public bool IsAssociationForRole(IRoleType roleType, Strategy forRole)
        {
            if (roleType.IsOne)
            {
                var compositeRole = this.GetCompositeRoleIfInstantiated(roleType);
                return compositeRole == forRole;
            }

            var compositesRole = this.GetCompositesRoleIfInstantiated(roleType);
            return compositesRole.Contains(forRole);
        }

        public bool HasChanged(IRoleType roleType) => this.ChangedRoleByRelationType?.ContainsKey(roleType.RelationType) ?? false;

        public void RestoreRole(IRoleType roleType)
        {
            this.ChangedRoleByRelationType?.Remove(roleType.RelationType);
            this.OriginalCollections?.Remove(roleType.RelationType);
        }

        protected abstract void OnChange();

        private void SetChangedRole(IRoleType roleType, object role)
        {
            this.ChangedRoleByRelationType ??= new Dictionary<IRelationType, object>();
            if (roleType.IsMany && this.TrackOriginalCollections && !this.ChangedRoleByRelationType.ContainsKey(roleType.RelationType))
            {
                this.OriginalCollections ??= new Dictionary<IRelationType, object>();
                this.OriginalCollections.Add(roleType.RelationType, this.Record?.GetRole(roleType));
            }

            this.ChangedRoleByRelationType[roleType.RelationType] = role;
            this.OnChange();
        }

        private Strategy GetCompositeRoleIfInstantiated(IRoleType roleType)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return (Strategy)changedRole;
            }

            var role = this.Record?.GetRole(roleType);
            return role == null ? null : this.Session.GetStrategy((long)role);
        }

        private IRange<Strategy> GetCompositesRoleIfInstantiated(IRoleType roleType)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return (IRange<Strategy>)changedRole;
            }

            var role = (IRange<long>)this.Record?.GetRole(roleType);
            return role == null ? EmptyRange<Strategy>.Instance : this.Ranges.Import(role.Select(v => this.Session.GetStrategy(v)).Where(v => v != null));
        }
        private bool SameCompositeRole(IRoleType roleType, Strategy role)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return role == changedRole;
            }

            var changedRoleId = this.Record?.GetRole(roleType);

            if (role == null)
            {
                // A role that the user may write but not read can hold an object.
                return changedRoleId == null && IsRoleKnown(this.Record, roleType);
            }

            if (changedRoleId == null)
            {
                return false;
            }

            return role.Id == (long)changedRoleId;
        }

        private bool SameCompositesRole(IRoleType roleType, IRange<Strategy> role)
        {
            if (this.TryGetSessionRole(roleType.RelationType, out var changedRole))
            {
                return role.Equals(changedRole);
            }

            var recordRanges = this.Session.Workspace.RecordRanges;
            return recordRanges.Ensure(this.Record?.GetRole(roleType)).Equals(recordRanges.Import(role.Select(v => v.Id)));
        }

        private bool TryGetSessionRole(IRelationType relationType, out object role)
        {
            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(relationType, out role))
            {
                return true;
            }

            if (this.PushedRoleByRelationType != null && this.PushedRoleByRelationType.TryGetValue(relationType, out role))
            {
                return true;
            }

            role = null;
            return false;
        }

        // The pushed values with the pending edits on top.
        private Dictionary<IRelationType, object> SessionRoles()
        {
            if (this.PushedRoleByRelationType == null)
            {
                return this.ChangedRoleByRelationType != null ? new Dictionary<IRelationType, object>(this.ChangedRoleByRelationType) : null;
            }

            var roles = new Dictionary<IRelationType, object>(this.PushedRoleByRelationType);
            if (this.ChangedRoleByRelationType != null)
            {
                foreach (var kvp in this.ChangedRoleByRelationType)
                {
                    roles[kvp.Key] = kvp.Value;
                }
            }

            return roles;
        }

        private static bool SameValue(object left, object right) =>
            left is byte[] a && right is byte[] b ? a.SequenceEqual(b) : Equals(left, right);

        private static bool IsRoleKnown(IRecord record, IRoleType roleType) =>
            record is not DatabaseRecord databaseRecord || databaseRecord.IsRoleKnown(roleType);

        private void AssertStrategy(Strategy strategy)
        {
            if (strategy == null)
            {
                throw new Exception("Strategy is not in Session.");
            }
        }

        #region Proxy Properties

        protected long Id => this.Strategy.Id;

        protected IClass Class => this.Strategy.Class;

        protected Session Session => this.Strategy.Session;

        protected Workspace Workspace => this.Session.Workspace;

        private IRanges<Strategy> Ranges => this.Strategy.Session.Workspace.StrategyRanges;

        #endregion
    }
}
