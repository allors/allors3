// <copyright file="DatabaseOriginState.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Workspace.Adapters.Local
{
    using Meta;
    using Ranges;

    internal sealed class DatabaseOriginState : Adapters.DatabaseOriginState
    {
        internal DatabaseOriginState(Strategy strategy, Adapters.DatabaseRecord record) : base(record) => this.Strategy = strategy;

        public override Adapters.Strategy Strategy { get; }

        protected override bool TrackOriginalCollections => !this.Strategy.IsNew;

        internal IRange<long> OriginalIds(IRoleType roleType) => this.Session.Workspace.RecordRanges.Ensure(this.OriginalCollections[roleType.RelationType]);

        protected override Adapters.DatabaseRecord WithCurrentAccess(Adapters.DatabaseRecord original, Adapters.DatabaseRecord current, IPullResultInternals pull) =>
            ((DatabaseRecord)original)?.WithAccessFrom((DatabaseRecord)current, (Pull)pull, this.Session.Workspace.RecordRanges);
    }
}
