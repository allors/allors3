// <copyright file="Test.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace
{
    using System.Threading.Tasks;
    using Allors.Workspace;
    using Xunit;

    public interface IProfile : IAsyncLifetime
    {
        IWorkspace CreateExclusiveWorkspace();

        IWorkspace CreateWorkspace();

        IWorkspace Workspace { get; }

        Task Login(string userName);

        // Gives the unit sample its state, without a value for step 0 and with a value for each unit for step 1, and
        // answers its id.
        Task<long> SetupUnitSample(int step);
    }
}
