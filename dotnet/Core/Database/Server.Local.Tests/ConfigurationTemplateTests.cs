// <copyright file="ConfigurationTemplateTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System;
    using System.IO;
    using System.Text.Json;
    using Xunit;

    public class ConfigurationTemplateTests
    {
        [Theory]
        [InlineData("snapshot")]
        [InlineData("sqlclient")]
        [InlineData("npgsql")]
        [InlineData("localdb")]
        public void TheTokenLifetimeOfATemplateIsATimeSpan(string name)
        {
            // The server reads JwtToken:Expiration as a TimeSpan, and gives a token the default lifetime when
            // the value is not one.
            using var template = JsonDocument.Parse(File.ReadAllBytes(FindTemplate(name)));
            var expiration = template.RootElement.GetProperty("JwtToken").GetProperty("Expiration").GetString();

            Assert.True(TimeSpan.TryParse(expiration, out var lifetime), $"JwtToken:Expiration of config/{name} is '{expiration}', which is not a TimeSpan.");
            Assert.Equal(TimeSpan.FromDays(30), lifetime);
        }

        // The file core/appsettings.json of the template config/<name> of the repository that holds the tests.
        private static string FindTemplate(string name)
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            {
                var file = Path.Combine(directory.FullName, "config", name, "core", "appsettings.json");
                if (File.Exists(file))
                {
                    return file;
                }
            }

            throw new InvalidOperationException($"No template config/{name} was found in '{AppContext.BaseDirectory}' or a folder above it. Run the tests from a clone of the repository.");
        }
    }
}
