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
        private Dictionary<IRelationType, (IRange<Strategy> Added, IRange<long> Removed)> collectionEdits;

        public abstract Strategy Strategy { get; }

        protected bool HasChanges => this.Record == null || this.ChangedRoleByRelationType?.Count > 0;

        protected abstract IEnumerable<IRoleType> RoleTypes { get; }

        protected abstract IRecord Record { get; }

        protected virtual IRecord MergeBaseline => this.Record;

        protected IRecord PreviousRecord { get; set; }

        public Dictionary<IRelationType, object> ChangedRoleByRelationType { get; private set; }

        // The Local adapter pushes a collection of an object from the database as the members that the session added and removed.
        protected virtual bool TrackCollectionEdits => false;

        private Dictionary<IRelationType, object> PreviousChangedRoleByRelationType { get; set; }

        private bool CheckpointIncludesCurrentEdits { get; set; }

        public object GetUnitRole(IRoleType roleType)
        {
            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var role))
            {
                return role;
            }

            return this.Record?.GetRole(roleType);
        }

        public void SetUnitRole(IRoleType roleType, object role) => this.SetChangedRole(roleType, role);

        public Strategy GetCompositeRole(IRoleType roleType)
        {
            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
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
            if (this.GetCollectionEdit(roleType.RelationType) is { } edit)
            {
                return this.ApplyCollectionEdit(this.Record, roleType, edit, true);
            }

            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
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
            var associationType = roleType.AssociationType;
            var previousAssociation = this.Session.GetCompositeAssociation(roleToAdd, associationType);

            var role = this.GetCompositesRole(roleType);

            if (role.Contains(roleToAdd))
            {
                return;
            }

            role = this.Ranges.Add(role, roleToAdd);
            this.SetChangedRole(roleType, role);

            if (associationType.IsMany)
            {
                return;
            }

            // OneToMany
            previousAssociation?.SetRole(roleType, null);
        }

        public void RemoveCompositesRole(IRoleType roleType, Strategy roleToRemove)
        {
            var role = this.GetCompositesRole(roleType);

            if (!IsRoleKnown(this.Record, roleType) && !roleToRemove.IsNew &&
                roleType.ObjectType is IComposite objectType && objectType.IsAssignableFrom(roleToRemove.Class))
            {
                // Remember the named member even when its membership is hidden.
                var relationType = roleType.RelationType;
                var removed = this.GetCollectionEdit(relationType)?.Removed;
                this.collectionEdits ??= new();
                this.collectionEdits[relationType] = (role, this.Workspace.RecordRanges.Add(removed, roleToRemove.Id));
            }
            else if (!role.Contains(roleToRemove))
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

            var previousRole = this.GetCompositesRoleIfInstantiated(roleType);

            this.SetChangedRole(roleType, role);

            var associationType = roleType.AssociationType;
            if (associationType.IsMany)
            {
                return;
            }

            // OneToMany
            foreach (var addedRole in role.Except(previousRole))
            {
                var previousAssociation = this.Session.GetCompositeAssociation(addedRole, associationType);
                previousAssociation?.SetRole(roleType, null);
            }
        }

        public void Checkpoint(ChangeSet changeSet)
        {
            var changes = this.ChangedRoleByRelationType != null ? new Dictionary<IRelationType, object>(this.ChangedRoleByRelationType) : null;
            if (this.collectionEdits != null)
            {
                foreach (var entry in this.collectionEdits)
                {
                    changes[entry.Key] = this.CollectionMembers(this.Record, entry.Key.RoleType, entry.Value);
                }
            }

            var recordChanged = this.PreviousRecord != this.Record;
            var sameVersion = recordChanged && this.PreviousRecord?.Version == this.Record?.Version;
            var sameVisibility = sameVersion && this.PreviousRecord is DatabaseRecord previousRecord && this.Record is DatabaseRecord currentRecord &&
                previousRecord.HasSameReadableRoles(currentRecord);
            var roleTypes = recordChanged
                ? this.RoleTypes
                : changes?.Keys.Select(v => v.RoleType) ?? Enumerable.Empty<IRoleType>();

            foreach (var roleType in roleTypes)
            {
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
            this.CheckpointIncludesCurrentEdits = changes != null;
        }

        protected virtual bool IsReadable(IRecord record, IRoleType roleType) => true;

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
                var original = this.Record?.GetRole(roleType);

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
                        OriginalRole = original != null ? this.Session.GetStrategy((long)original) : null,
                        ChangedRole = (Strategy)changed,
                    });
                }
                else
                {
                    diffs.Add(new CompositesDiff(relationType, this.Strategy)
                    {
                        OriginalRoles = original != null ? ranges.Ensure(original).Select(v => this.Session.GetStrategy(v)).ToArray() : Array.Empty<Strategy>(),
                        ChangedRoles = this.GetCompositesRoleIfInstantiated(roleType).Save() ?? Array.Empty<Strategy>(),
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

                if (!IsRoleKnown(baseline, roleType) || !IsRoleKnown(newRecord, roleType))
                {
                    return false;
                }

                var original = baseline?.GetRole(roleType);
                var newOriginal = newRecord?.GetRole(roleType);

                if (roleType.ObjectType.IsUnit)
                {
                    if (!Equals(original, newOriginal))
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
            // Discard the edits seen at the last checkpoint, keeping any changes brought by a pull.
            if (this.CheckpointIncludesCurrentEdits)
            {
                this.PreviousChangedRoleByRelationType = null;
            }

            this.ClearEdits();
        }

        protected void ClearEdits()
        {
            this.ChangedRoleByRelationType = null;
            this.collectionEdits = null;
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
            this.collectionEdits?.Remove(roleType.RelationType);
        }

        public (IRange<Strategy> Added, IRange<long> Removed)? GetCollectionEdit(IRelationType relationType) =>
            this.collectionEdits != null && this.collectionEdits.TryGetValue(relationType, out var edit) ? edit : null;

        protected void RebaseCollections(IRecord previous, IRecord next)
        {
            if (ReferenceEquals(previous, next) || previous == null || next == null || previous.Version != next.Version || this.ChangedRoleByRelationType == null)
            {
                return;
            }

            var ranges = this.Workspace.RecordRanges;
            foreach (var entry in this.ChangedRoleByRelationType.ToArray())
            {
                var relationType = entry.Key;
                var roleType = relationType.RoleType;
                if (roleType.ObjectType.IsUnit || roleType.IsOne)
                {
                    continue;
                }

                var original = ranges.Ensure(previous.GetRole(roleType));
                if (original.Equals(ranges.Ensure(next.GetRole(roleType))))
                {
                    continue;
                }

                // A change of read access changes the visible members, independently of the pending edits.
                this.collectionEdits ??= new();
                if (!this.collectionEdits.TryGetValue(relationType, out var edit))
                {
                    edit = this.CollectionEdit(original, (IRange<Strategy>)entry.Value);
                    this.collectionEdits.Add(relationType, edit);
                }

                this.ChangedRoleByRelationType[relationType] = this.ApplyCollectionEdit(next, roleType, edit, false);
            }
        }

        private (IRange<Strategy> Added, IRange<long> Removed) CollectionEdit(IRange<long> original, IRange<Strategy> members, IRange<long> priorRemovals = null)
        {
            var ranges = this.Workspace.RecordRanges;
            var added = this.Ranges.Import(members.Where(v => !original.Contains(v.Id)));
            var removed = ranges.Except(original, ranges.Import(members.Select(v => v.Id)));
            // A new selection cannot cancel removals of members that are still hidden.
            return (added, ranges.Union(removed, ranges.Except(priorRemovals, original)));
        }

        private IRange<long> CollectionMembers(IRecord record, IRoleType roleType, (IRange<Strategy> Added, IRange<long> Removed) edit)
        {
            var ranges = this.Workspace.RecordRanges;
            var retained = ranges.Except(ranges.Ensure(record.GetRole(roleType)), edit.Removed);
            return ranges.Union(retained, ranges.Import(edit.Added.Select(v => v.Id)));
        }

        private IRange<Strategy> ApplyCollectionEdit(IRecord record, IRoleType roleType,
            (IRange<Strategy> Added, IRange<long> Removed) edit, bool requireAll)
        {
            var members = this.CollectionMembers(record, roleType, edit).Select(id =>
            {
                var member = this.Session.GetStrategy(id);
                if (requireAll)
                {
                    this.AssertStrategy(member);
                }

                return member;
            });
            return this.Ranges.Import(members.Where(v => v != null));
        }

        protected abstract void OnChange();

        private void SetChangedRole(IRoleType roleType, object role)
        {
            var relationType = roleType.RelationType;
            if (this.GetCollectionEdit(relationType) is { } edit)
            {
                var original = this.Workspace.RecordRanges.Ensure(this.Record.GetRole(roleType));
                this.collectionEdits[relationType] = this.CollectionEdit(original, (IRange<Strategy>)role, edit.Removed);
            }
            else if (roleType.IsMany && this.TrackCollectionEdits && this.Record != null)
            {
                // The edit starts from the members that the record shows, so a push keeps the members that the record leaves out.
                var original = this.Workspace.RecordRanges.Ensure(this.Record.GetRole(roleType));
                this.collectionEdits ??= new();
                this.collectionEdits.Add(relationType, this.CollectionEdit(original, (IRange<Strategy>)role));
            }

            this.ChangedRoleByRelationType ??= new Dictionary<IRelationType, object>();
            this.ChangedRoleByRelationType[roleType.RelationType] = role;
            this.OnChange();
        }

        private Strategy GetCompositeRoleIfInstantiated(IRoleType roleType)
        {
            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
            {
                return (Strategy)changedRole;
            }

            var role = this.Record?.GetRole(roleType);
            return role == null ? null : this.Session.GetStrategy((long)role);
        }

        private IRange<Strategy> GetCompositesRoleIfInstantiated(IRoleType roleType)
        {
            if (this.GetCollectionEdit(roleType.RelationType) is { } edit)
            {
                return this.ApplyCollectionEdit(this.Record, roleType, edit, false);
            }

            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
            {
                return (IRange<Strategy>)changedRole;
            }

            var role = (IRange<long>)this.Record?.GetRole(roleType);
            return role == null ? EmptyRange<Strategy>.Instance : this.Ranges.Import(role.Select(v => this.Session.GetStrategy(v)).Where(v => v != null));
        }
        private bool SameCompositeRole(IRoleType roleType, Strategy role)
        {
            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
            {
                return role == changedRole;
            }

            var changedRoleId = this.Record?.GetRole(roleType);

            if (role == null)
            {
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
            if (this.GetCollectionEdit(roleType.RelationType) is { } edit)
            {
                var ranges = this.Workspace.RecordRanges;
                return this.CollectionMembers(this.Record, roleType, edit).Equals(ranges.Import(role.Select(v => v.Id)));
            }

            if (this.ChangedRoleByRelationType != null && this.ChangedRoleByRelationType.TryGetValue(roleType.RelationType, out var changedRole))
            {
                return role.Equals(changedRole);
            }

            var recordRanges = this.Workspace.RecordRanges;
            return recordRanges.Ensure(this.Record?.GetRole(roleType)).Equals(recordRanges.Import(role.Select(v => v.Id)));
        }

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
