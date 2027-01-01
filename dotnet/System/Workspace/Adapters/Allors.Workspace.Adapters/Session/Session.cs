// <copyright file="RemoteSession.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Collections;
    using Data;
    using Derivations;
    using Meta;

    public abstract class Session : ISession
    {
        private readonly Dictionary<IClass, ISet<Strategy>> strategiesByClass;

        protected ISet<IDependency> dependencies;

        private IDictionary<IRoleType, ISet<IRule>> activeRulesByRoleType;

        protected Session(Workspace workspace, ISessionServices sessionServices)
        {
            this.Workspace = workspace;
            this.Services = sessionServices;

            this.StrategyByWorkspaceId = new Dictionary<long, Strategy>();
            this.strategiesByClass = new Dictionary<IClass, ISet<Strategy>>();
            this.SessionOriginState = new SessionOriginState(workspace.StrategyRanges);

            this.ChangeSetTracker = new ChangeSetTracker(this);
            this.PushToDatabaseTracker = new PushToDatabaseTracker();

            this.Services.OnInit(this);
        }

        // TODO: push to concrete classes and implement
        public ISet<IDependency> Dependencies => EmptySet<IDependency>.Instance;

        public bool HasChanges => this.StrategyByWorkspaceId.Any(kvp => kvp.Value.HasChanges);

        public ISessionServices Services { get; }

        IWorkspace ISession.Workspace => this.Workspace;

        public event EventHandler OnChange;

        public virtual void OnChanged(EventArgs e) => this.OnChange?.Invoke(this, e);

        public Workspace Workspace { get; }

        public ChangeSetTracker ChangeSetTracker { get; }

        public PushToDatabaseTracker PushToDatabaseTracker { get; }

        public SessionOriginState SessionOriginState { get; }

        protected Dictionary<long, Strategy> StrategyByWorkspaceId { get; }

        public override string ToString() => $"session: {base.ToString()}";

        internal static bool IsNewId(long id) => id < 0;

        public void Activate(IEnumerable<IRule> rules)
        {
            if (rules == null)
            {
                return;
            }


            if (this.activeRulesByRoleType == null)
            {
                this.activeRulesByRoleType = new Dictionary<IRoleType, ISet<IRule>>();
                this.dependencies = new HashSet<IDependency>();
            }

            foreach (var rule in rules)
            {
                if (!this.activeRulesByRoleType.TryGetValue(rule.RoleType, out var activeRules))
                {
                    activeRules = new HashSet<IRule>();
                    this.activeRulesByRoleType.Add(rule.RoleType, activeRules);
                }

                activeRules.Add(rule);
                if (rule.Dependencies == null)
                {
                    continue;
                }

                foreach (var dependency in rule.Dependencies)
                {
                    this.dependencies.Add(dependency);
                }
            }
        }

        public IRule Resolve(Strategy strategy, IRoleType roleType)
        {
            if (this.activeRulesByRoleType != null && this.activeRulesByRoleType.TryGetValue(roleType, out var activeRules) && activeRules.Count > 0)
            {
                var rule = this.Workspace.GetRule(roleType, strategy);

                if (rule != null && activeRules.Contains(rule))
                {
                    return rule;
                }
            }

            return null;
        }

        public void Reset()
        {
            // A pull can put an object in the change set even when it has no pending edit.
            // The reset takes no checkpoint, so the next one still reports what the session collected before it.
            if (this.PushToDatabaseTracker.Created != null)
            {
                foreach (var strategy in this.PushToDatabaseTracker.Created)
                {
                    strategy.DatabaseOriginState.Reset();
                }
            }

            if (this.PushToDatabaseTracker.Changed != null)
            {
                foreach (var state in this.PushToDatabaseTracker.Changed)
                {
                    state.Reset();
                }

                this.PushToDatabaseTracker.Changed = null;
            }
        }

        public abstract T Create<T>(IClass @class) where T : class, IObject;

        public T Create<T>() where T : class, IObject => this.Create<T>((IClass)this.Workspace.DatabaseConnection.Configuration.ObjectFactory.GetObjectType<T>());
        public IChangeSet Checkpoint()
        {
            var changeSet = new ChangeSet(this, this.ChangeSetTracker.Created, this.ChangeSetTracker.Instantiated);

            if (this.ChangeSetTracker.DatabaseOriginStates != null)
            {
                foreach (var databaseOriginState in this.ChangeSetTracker.DatabaseOriginStates)
                {
                    databaseOriginState.Checkpoint(changeSet);
                }
            }

            this.SessionOriginState.Checkpoint(changeSet);

            this.ChangeSetTracker.Created = null;
            this.ChangeSetTracker.Instantiated = null;
            this.ChangeSetTracker.DatabaseOriginStates = null;

            return changeSet;
        }

        #region Instantiate
        public T Instantiate<T>(IObject @object) where T : class, IObject => this.Instantiate<T>(@object.Id);

        public T Instantiate<T>(T @object) where T : class, IObject => this.Instantiate<T>(@object.Id);

        public T Instantiate<T>(long? id) where T : class, IObject => id.HasValue ? this.Instantiate<T>((long)id) : default;

        public T Instantiate<T>(long id) where T : class, IObject => (T)this.GetStrategy(id)?.Object;

        public T Instantiate<T>(string idAsString) where T : class, IObject => long.TryParse(idAsString, out var id) ? (T)this.GetStrategy(id)?.Object : default;

        public IEnumerable<T> Instantiate<T>(IEnumerable<IObject> objects) where T : class, IObject => objects.Select(this.Instantiate<T>);

        public IEnumerable<T> Instantiate<T>(IEnumerable<T> objects) where T : class, IObject => objects.Select(this.Instantiate);

        public IEnumerable<T> Instantiate<T>(IEnumerable<long> ids) where T : class, IObject => ids.Select(this.Instantiate<T>);

        public IEnumerable<T> Instantiate<T>(IEnumerable<string> ids) where T : class, IObject => this.Instantiate<T>(ids.Select(
            v =>
            {
                long.TryParse(v, out var id);
                return id;
            }));

        public IEnumerable<T> Instantiate<T>() where T : class, IObject
        {
            var objectType = (IComposite)this.Workspace.DatabaseConnection.Configuration.ObjectFactory.GetObjectType<T>();
            return this.Instantiate<T>(objectType);
        }

        public IEnumerable<T> Instantiate<T>(IComposite objectType) where T : class, IObject
        {
            foreach (var @class in objectType.Classes)
            {
                if (this.strategiesByClass.TryGetValue(@class, out var strategies))
                {
                    foreach (var strategy in strategies)
                    {
                        yield return (T)strategy.Object;
                    }
                }
            }
        }

        #endregion

        public Strategy GetStrategy(long id)
        {
            if (id == 0)
            {
                return null;
            }

            return this.StrategyByWorkspaceId.TryGetValue(id, out var sessionStrategy) ? sessionStrategy : null;
        }

        public Strategy GetCompositeAssociation(Strategy role, IAssociationType associationType)
        {
            var roleType = associationType.RoleType;

            foreach (var association in this.StrategiesForClass(associationType.ObjectType))
            {
                if (!association.CanRead(roleType))
                {
                    continue;
                }

                if (association.IsCompositeAssociationForRole(roleType, role))
                {
                    return association;
                }
            }

            return null;
        }

        public IEnumerable<Strategy> GetCompositesAssociation(Strategy role, IAssociationType associationType)
        {
            var roleType = associationType.RoleType;

            foreach (var association in this.StrategiesForClass(associationType.ObjectType))
            {
                if (!association.CanRead(roleType))
                {
                    continue;
                }

                if (association.IsCompositesAssociationForRole(roleType, role))
                {
                    yield return association;
                }
            }
        }

        protected void AddStrategy(Strategy strategy)
        {
            this.StrategyByWorkspaceId.Add(strategy.Id, strategy);

            var @class = strategy.Class;
            if (!this.strategiesByClass.TryGetValue(@class, out var strategies))
            {
                this.strategiesByClass[@class] = new HashSet<Strategy> { strategy };
            }
            else
            {
                strategies.Add(strategy);
            }
        }

        protected void ApplyPull(IPullResultInternals pull, IEnumerable<long> ids, Func<DatabaseRecord, Strategy> createStrategy)
        {
            var changes = 0;
            foreach (var id in ids)
            {
                if (this.StrategyByWorkspaceId.TryGetValue(id, out var strategy))
                {
                    if (!strategy.DatabaseOriginState.ApplyPull(pull))
                    {
                        continue;
                    }

                    this.ChangeSetTracker.TrackDatabaseChange(strategy.DatabaseOriginState);
                }
                else
                {
                    strategy = createStrategy(this.Workspace.DatabaseConnection.GetRecord(id));
                    this.AddStrategy(strategy);
                    this.ChangeSetTracker.TrackInstantiation(strategy);
                }

                ++changes;
            }

            // A handler may read an included object or take a checkpoint on the first notification.
            for (var i = 0; i < changes; ++i)
            {
                this.OnChanged(EventArgs.Empty);
            }
        }

        public void OnDatabasePushResponseNew(long workspaceId, long databaseId) =>
            this.AssignDatabaseId(workspaceId, databaseId).OnDatabasePushed();

        protected void OnDatabasePushResponse(long id, Dictionary<IRelationType, object> submitted, long? databaseId = null)
        {
            var strategy = databaseId.HasValue ? this.AssignDatabaseId(id, databaseId.Value) : this.GetStrategy(id);
            var state = strategy.DatabaseOriginState;
            state.OnPushed(submitted);
            if (strategy.HasChanges)
            {
                // An object that just received its database id can already have another edit.
                this.PushToDatabaseTracker.OnChanged(state);
            }
            else
            {
                this.PushToDatabaseTracker.Changed?.Remove(state);
            }
        }

        private Strategy AssignDatabaseId(long workspaceId, long databaseId)
        {
            var strategy = this.StrategyByWorkspaceId[workspaceId];
            this.PushToDatabaseTracker.Created.Remove(strategy);
            strategy.OnDatabasePushNewId(databaseId);
            this.AddStrategy(strategy);
            return strategy;
        }

        private IEnumerable<Strategy> StrategiesForClass(IComposite objectType)
        {
            // TODO: Optimize
            var classes = new HashSet<IClass>(objectType.Classes);
            return this.StrategyByWorkspaceId.Where(v => classes.Contains(v.Value.Class)).Select(v => v.Value).Distinct();
        }

        public abstract Task<IInvokeResult> InvokeAsync(Method method, InvokeOptions options = null);
        public abstract Task<IInvokeResult> InvokeAsync(Method[] methods, InvokeOptions options = null);
        public abstract Task<IPullResult> CallAsync(object args, string name);
        public abstract Task<IPullResult> PullAsync(params Pull[] pull);
        public abstract Task<IPushResult> PushAsync();


    }
}
