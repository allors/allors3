using System;
using System.IO;
using System.Linq;
using Nuke.Common;
using Nuke.Common.IO;

partial class Build : NukeBuild
{
    private const string ConfigRootVariable = "ALLORS_CONFIG_ROOT";

    [Parameter("Configuration to build - Default is 'Debug' (local) or 'Release' (server)")]
    private readonly Configuration Configuration = IsLocalBuild ? Configuration.Debug : Configuration.Release;

    /// <summary>
    /// The tests, the command-line tool and the server that the targets start read their settings below the
    /// configuration root that <c>ALLORS_CONFIG_ROOT</c> names. Nothing takes its place: the build stops
    /// here, before any target, when the variable is not set or is not an absolute path.
    /// </summary>
    protected override void OnBuildInitialized()
    {
        base.OnBuildInitialized();

        var example = RootDirectory / "config" / "snapshot";
        if (EnvironmentInfo.HasArgument("provider"))
        {
            Assert.Fail($"The --provider option has been removed. Set {ConfigRootVariable} to the full path of the intended configuration root, for example '{example}'.");
        }

        // Nuke gave the option the value of the environment variable PROVIDER or NUKE_PROVIDER as well.
        var variable = new[] { "PROVIDER", "NUKE_PROVIDER" }.FirstOrDefault(v => !string.IsNullOrWhiteSpace(EnvironmentInfo.GetVariable<string>(v)));
        if (variable != null)
        {
            Assert.Fail($"The {variable} environment variable is set, and the --provider option that it filled has been removed. Unset it, and set {ConfigRootVariable} to the full path of the intended configuration root, for example '{example}'.");
        }

        var root = System.Environment.GetEnvironmentVariable(ConfigRootVariable);
        if (string.IsNullOrWhiteSpace(root))
        {
            Assert.Fail($"{ConfigRootVariable} is not set. Set it to a configuration root, for example '{example}'.");
        }

        // The targets start their programs in other folders, where a relative path names another folder.
        if (!Path.IsPathFullyQualified(root))
        {
            Assert.Fail($"{ConfigRootVariable} is '{root}', which is not an absolute path. Set it to the full path of a configuration root, for example '{example}'.");
        }

        Serilog.Log.Information("Configuration root: {Root}", root);
    }

    private Target Clean => _ => _
        .Executes(() =>
        {
            static void Delete(DirectoryInfo directoryInfo)
            {
                directoryInfo.Refresh();
                if (!directoryInfo.Exists) return;
                if (new[] { "node_modules", "packages", "out-tsc", "bin", "obj", "generated" }.Contains(
                    directoryInfo.Name.ToLowerInvariant()))
                {
                    ((AbsolutePath)directoryInfo.FullName).DeleteDirectory();
                    return;
                }

                if (directoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                foreach (var child in directoryInfo.GetDirectories())
                {
                    Delete(child);
                }
            }

            foreach (var path in new[] { Paths.DotnetSystem, Paths.DotnetCore })
            {
                foreach (var child in new DirectoryInfo(path).GetDirectories().Where(v => !v.Name.Equals("build")))
                {
                    Delete(child);
                }
            }

            Paths.Artifacts.DeleteDirectory();
        });


    private Target Install => _ => _
        .DependsOn(TypescriptInstall);

    private Target Merge => _ => _
       .DependsOn(DotnetCoreMerge);

    private Target Generate => _ => _
        .DependsOn(DotnetSystemAdaptersGenerate)
        .DependsOn(DotnetCoreGenerate);

    private Target Default => _ => _
        .DependsOn(Install)
        .DependsOn(Generate);

    private Target ShowVersion => _ => _
        .Executes(() =>
        {
            Serilog.Log.Information("Version:                      {V}", Versioning.Version);
            Serilog.Log.Information("AssemblyVersion:              {V}", Versioning.AssemblyVersion);
            Serilog.Log.Information("AssemblyInformationalVersion: {V}", Versioning.AssemblyInformationalVersion);
            Serilog.Log.Information("NuGetPackageVersion:          {V}", Versioning.NuGetPackageVersion);
            Serilog.Log.Information("NpmPackageVersion:            {V}", Versioning.NpmPackageVersion);
        });
}
