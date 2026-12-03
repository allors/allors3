// <copyright file="IPopulationEpoch.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database
{
    /// <summary>
    /// An adapter that can retain transactions across a population replacement exposes the epoch on both
    /// the database and each transaction. Object ids and versions can be reused in a different epoch.
    /// </summary>
    public interface IPopulationEpoch
    {
        long Epoch { get; }
    }
}
