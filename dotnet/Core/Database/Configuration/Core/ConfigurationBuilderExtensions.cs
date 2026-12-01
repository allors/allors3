// <copyright file="ConfigurationBuilderExtensions.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the DomainTest type.</summary>

namespace Allors.Database.Configuration
{
    using System;
    using System.IO;
    using System.Linq;
    using Microsoft.Extensions.Configuration;

    public static class ConfigurationBuilderExtensions
    {
        /// <summary>
        /// The environment variable that names the configuration root: the folder that holds one folder
        /// of settings for every application.
        /// </summary>
        public const string ConfigRootVariable = "ALLORS_CONFIG_ROOT";

        /// <summary>
        /// Adds the settings of an application: <c>appsettings.json</c> in the folder that carries the name
        /// of the application below the configuration root, and then the environment variables, which
        /// override the file. Nothing takes the place of a configuration root: this throws when
        /// <see cref="ConfigRootVariable"/> is not set or is not an absolute path, and when the file does
        /// not exist.
        /// </summary>
        public static IConfigurationBuilder AddAllorsConfiguration(this IConfigurationBuilder configurationBuilder, string application)
        {
            var configRoot = Environment.GetEnvironmentVariable(ConfigRootVariable);
            if (string.IsNullOrWhiteSpace(configRoot))
            {
                throw new InvalidOperationException($"{ConfigRootVariable} is not set. Set it to the folder that holds '{application}/appsettings.json'.");
            }

            // A relative path would name another folder for every working directory.
            if (!Path.IsPathFullyQualified(configRoot))
            {
                throw new InvalidOperationException($"{ConfigRootVariable} is '{configRoot}', which is not an absolute path. Set it to the full path of the folder that holds '{application}/appsettings.json'.");
            }

            var file = Path.Combine(Path.GetFullPath(configRoot), application, "appsettings.json");
            if (!File.Exists(file))
            {
                throw new InvalidOperationException($"{ConfigRootVariable} is '{configRoot}', and '{file}' does not exist. Create that file, or set {ConfigRootVariable} to the folder that holds '{application}/appsettings.json'.");
            }

            configurationBuilder.AddJsonFile(file, false);
            configurationBuilder.AddEnvironmentVariables();
            configurationBuilder.Add(new Origin(file));

            return configurationBuilder;
        }

        /// <summary>
        /// Throws when one of the settings has no value. The message names those settings and the
        /// environment variables that set them and, for a configuration that
        /// <see cref="AddAllorsConfiguration"/> built, the file of the application.
        /// </summary>
        public static void Require(this IConfiguration configuration, params string[] keys)
        {
            var missing = keys.Where(v => string.IsNullOrWhiteSpace(configuration[v])).ToArray();
            if (missing.Length == 0)
            {
                return;
            }

            var settings = string.Join(", ", missing.Select(v => $"'{v}'"));
            var variables = string.Join(", ", missing.Select(v => $"'{v.Replace(":", "__")}'"));
            var message = $"The configuration has no value for {settings}.";

            var origin = (configuration as IConfigurationRoot)?.Providers.OfType<Origin>().LastOrDefault();
            if (origin != null)
            {
                message += $" Add the value to '{origin.File}', or set {variables} in the environment.";
            }

            throw new InvalidOperationException(message);
        }

        /// <summary>
        /// Records the file that <see cref="AddAllorsConfiguration"/> read the settings from, for the
        /// message of <see cref="Require"/>. It provides no settings.
        /// </summary>
        private sealed class Origin : ConfigurationProvider, IConfigurationSource
        {
            public Origin(string file) => this.File = file;

            public string File { get; }

            public IConfigurationProvider Build(IConfigurationBuilder builder) => this;
        }
    }
}
