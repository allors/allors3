// <copyright file="ChangeSet.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//   Defines the AllorsChangeSetMemory type.
// </summary>

namespace Allors.Database.Adapters.Sql
{
    using Ranges;

    // The objects that a role or an association that holds several objects gained, in Add, and lost,
    // in Remove, since the previous checkpoint. An object that was added and then removed, or removed
    // and then added, is in neither, so the two never hold the same object.
    internal struct ChangeTracker
    {
        internal IRange<long> Add { get; set; }

        internal IRange<long> Remove { get; set; }
    }
}
