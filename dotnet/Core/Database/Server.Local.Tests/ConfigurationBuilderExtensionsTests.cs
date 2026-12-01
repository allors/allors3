// <copyright file="ConfigurationBuilderExtensionsTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Allors.Database.Configuration;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Hosting;
    using Xunit;

    public class ConfigurationBuilderExtensionsTests : IDisposable
    {
        private const string Key = "ConfigurationBuilderExtensionsTests:Value";
        private const string Variable = "ConfigurationBuilderExtensionsTests__Value";

        private readonly string configRoot = Environment.GetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable);
        private readonly string directory = Path.Combine(Path.GetTempPath(), "allors-config-" + Guid.NewGuid().ToString("N"));

        public ConfigurationBuilderExtensionsTests() => Directory.CreateDirectory(this.directory);

        public void Dispose()
        {
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.configRoot);
            Environment.SetEnvironmentVariable(Variable, null);
            Directory.Delete(this.directory, true);
        }

        // Nothing takes the place of a configuration root: the environment variables alone are not read.
        [Fact]
        public void WithoutAConfigRootTheConfigurationStops()
        {
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, null);
            Environment.SetEnvironmentVariable(Variable, "environment");

            var exception = Assert.Throws<InvalidOperationException>(() => new ConfigurationBuilder().AddAllorsConfiguration("core"));

            Assert.Contains($"{ConfigurationBuilderExtensions.ConfigRootVariable} is not set", exception.Message);
            Assert.Contains("'core/appsettings.json'", exception.Message);
        }

        // A relative path would name another folder for every working directory.
        [Fact]
        public void ARelativeConfigRootStops()
        {
            var relative = Path.Combine("config", "snapshot");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, relative);

            var exception = Assert.Throws<InvalidOperationException>(() => new ConfigurationBuilder().AddAllorsConfiguration("core"));

            Assert.Contains($"'{relative}'", exception.Message);
            Assert.Contains("not an absolute path", exception.Message);
        }

        [Fact]
        public void AConfigRootWithoutTheFileOfTheApplicationStops()
        {
            this.Write("custom/appsettings.json", "{ }");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);

            var exception = Assert.Throws<InvalidOperationException>(() => new ConfigurationBuilder().AddAllorsConfiguration("core"));

            Assert.Contains($"'{this.directory}'", exception.Message);
            Assert.Contains($"'{Path.Combine(this.directory, "core", "appsettings.json")}'", exception.Message);
        }

        [Fact]
        public void ServerReadsApplicationSettingsOnlyFromTheConfigRootAndEnvironment()
        {
            var httpPorts = Environment.GetEnvironmentVariable("HTTP_PORTS");
            var aspNetCoreHttpPorts = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
            IConfigurationRoot configuration = null;
            var stop = new InvalidOperationException("Stop after reading the server configuration.");

            try
            {
                this.Write("core/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""domain"", ""Domain"": ""domain"" } }");
                Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);
                Environment.SetEnvironmentVariable(Variable, "environment");
                Environment.SetEnvironmentVariable("HTTP_PORTS", null);
                Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", "18080");

                var exception = Assert.Throws<InvalidOperationException>(() => Allors.Server.Program.CreateHostBuilder(new[]
                    {
                        $"--{Key}=command-line",
                        "--ConfigurationBuilderExtensionsTests:CommandLine=command-line",
                    })
                    .UseEnvironment("ConfigurationTest")
                    .UseContentRoot(this.directory)
                    .ConfigureAppConfiguration((context, builder) =>
                    {
                        Assert.Equal("ConfigurationTest", context.HostingEnvironment.EnvironmentName);
                        Assert.Equal(this.directory, context.HostingEnvironment.ContentRootPath);
                        configuration = builder.Build();
                        // Inspect the actual server configuration without starting services or a database.
                        throw stop;
                    })
                    .Build());

                Assert.Same(stop, exception);
                Assert.Null(configuration["ConfigurationBuilderExtensionsTests:CommandLine"]);
                Assert.Equal("environment", configuration[Key]);
                Assert.Equal("domain", configuration["ConfigurationBuilderExtensionsTests:Domain"]);
                Assert.Equal("18080", configuration["HTTP_PORTS"]);
            }
            finally
            {
                (configuration as IDisposable)?.Dispose();
                Environment.SetEnvironmentVariable("HTTP_PORTS", httpPorts);
                Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", aspNetCoreHttpPorts);
            }
        }

        // The server stops at the configuration root, before it asks for any setting.
        [Fact]
        public void ServerStopsWithoutAConfigRoot()
        {
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, null);

            var exception = Assert.Throws<InvalidOperationException>(() => Allors.Server.Program.CreateHostBuilder(Array.Empty<string>())
                .UseEnvironment("ConfigurationTest")
                .UseContentRoot(this.directory)
                .Build());

            Assert.Contains($"{ConfigurationBuilderExtensions.ConfigRootVariable} is not set", exception.Message);
            Assert.DoesNotContain("has no value", exception.Message);
        }

        // The generic web host reads `urls` from the application configuration before it falls back to
        // the host options, so the URL of the command line must be in the application configuration to
        // keep its precedence over ASPNETCORE_URLS; no other command-line value is read.
        [Theory]
        [InlineData(null)]
        [InlineData("--urls")]
        [InlineData("--urls=")]
        public void ServerKeepsTheUrlsOfTheCommandLineOverTheEnvironment(string option)
        {
            const string environmentUrl = "http://127.0.0.1:18080";
            const string commandLineUrl = "http://127.0.0.1:18081";
            var variables = new[] { "URLS", "urls", "DOTNET_URLS", "ASPNETCORE_URLS" }.ToDictionary(v => v, Environment.GetEnvironmentVariable);
            IConfigurationRoot configuration = null;
            var stop = new InvalidOperationException("Stop after reading the server configuration.");

            try
            {
                this.Write("core/appsettings.json", "{ }");
                Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);
                foreach (var name in variables.Keys)
                {
                    Environment.SetEnvironmentVariable(name, null);
                }

                Environment.SetEnvironmentVariable("ASPNETCORE_URLS", environmentUrl);

                var arguments = new List<string> { "--ConfigurationBuilderExtensionsTests:CommandLine=command-line" };
                if (option == "--urls")
                {
                    arguments.Add(option);
                    arguments.Add(commandLineUrl);
                }
                else if (option != null)
                {
                    arguments.Add(option + commandLineUrl);
                }

                var exception = Assert.Throws<InvalidOperationException>(() => Allors.Server.Program.CreateHostBuilder(arguments.ToArray())
                    .UseEnvironment("ConfigurationTest")
                    .UseContentRoot(this.directory)
                    .ConfigureAppConfiguration((context, builder) =>
                    {
                        configuration = builder.Build();
                        // Inspect the actual server configuration without starting services or a database.
                        throw stop;
                    })
                    .Build());

                Assert.Same(stop, exception);
                Assert.Equal(option == null ? environmentUrl : commandLineUrl, configuration[WebHostDefaults.ServerUrlsKey]);
                Assert.Null(configuration["ConfigurationBuilderExtensionsTests:CommandLine"]);
            }
            finally
            {
                (configuration as IDisposable)?.Dispose();
                foreach (var variable in variables)
                {
                    Environment.SetEnvironmentVariable(variable.Key, variable.Value);
                }
            }
        }

        [Fact]
        public void TheConfigRootHoldsTheSettingsOfAnApplication()
        {
            this.Write("core/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""core"" } }");
            this.Write("custom/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""custom"" } }");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);

            Assert.Equal("core", new ConfigurationBuilder().AddAllorsConfiguration("core").Build()[Key]);
            Assert.Equal("custom", new ConfigurationBuilder().AddAllorsConfiguration("custom").Build()[Key]);
        }

        // The folder of an application holds one file of settings. A file for an environment or for an
        // operating system and a folder below it are not read.
        [Fact]
        public void OnlyTheFileAppSettingsOfTheApplicationIsRead()
        {
            const string other = @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""other"", ""Other"": ""other"" } }";
            this.Write("core/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""core"" } }");
            this.Write("core/appsettings.Development.json", other);
            this.Write("core/appsettings.windows.json", other);
            this.Write("core/appsettings.linux.json", other);
            this.Write("core/appsettings.osx.json", other);
            this.Write("core/commands/appsettings.json", other);
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);

            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();

            Assert.Equal("core", configuration[Key]);
            Assert.Null(configuration["ConfigurationBuilderExtensionsTests:Other"]);
        }

        [Fact]
        public void EnvironmentVariablesOverrideTheConfigRoot()
        {
            this.Write("core/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""domain"" } }");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);
            Environment.SetEnvironmentVariable(Variable, "environment");

            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();

            Assert.Equal("environment", configuration[Key]);
        }

        [Fact]
        public void RequireAcceptsSettingsThatHaveAValue()
        {
            this.Write("core/appsettings.json", @"{ ""ConfigurationBuilderExtensionsTests"": { ""Value"": ""domain"" } }");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);

            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();

            configuration.Require(Key);
        }

        // The message says where to give a setting its value: the file of the application and the
        // environment variable.
        [Fact]
        public void RequireNamesTheSettingsWithoutAValueAndTheFileOfTheApplication()
        {
            this.Write("core/appsettings.json", "{ }");
            Environment.SetEnvironmentVariable(ConfigurationBuilderExtensions.ConfigRootVariable, this.directory);

            var configuration = new ConfigurationBuilder().AddAllorsConfiguration("core").Build();
            var exception = Assert.Throws<InvalidOperationException>(() => configuration.Require(Key, "ConfigurationBuilderExtensionsTests:Other"));

            Assert.Contains("'ConfigurationBuilderExtensionsTests:Value'", exception.Message);
            Assert.Contains("'ConfigurationBuilderExtensionsTests:Other'", exception.Message);
            Assert.Contains($"'{Variable}'", exception.Message);
            Assert.Contains($"'{Path.Combine(this.directory, "core", "appsettings.json")}'", exception.Message);
        }

        private void Write(string path, string json)
        {
            var file = Path.Combine(this.directory, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, json);
        }
    }
}
