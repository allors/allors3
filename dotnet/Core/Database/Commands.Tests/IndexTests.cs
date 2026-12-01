// <copyright file="IndexTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Commands.Tests
{
    using System;
    using Xunit;

    public sealed class IndexTests : IDisposable
    {
        private const string AdapterVariable = "adapter";

        private readonly string adapter = Environment.GetEnvironmentVariable(AdapterVariable);

        public IndexTests()
        {
            // Whatever adapter the configuration root names, the command takes a Snapshot database, which needs
            // no database server: the variable overrides the file.
            Environment.SetEnvironmentVariable(AdapterVariable, "snapshot");
        }

        public void Dispose() => Environment.SetEnvironmentVariable(AdapterVariable, this.adapter);

        [Fact]
        public void IndexSucceedsForAnAdapterThatKeepsNoIndexes()
        {
            var exitCode = Program.Main(new[] { "index" });

            Assert.Equal(ExitCode.Success, exitCode);
        }
    }
}
