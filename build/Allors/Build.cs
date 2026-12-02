using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Tools.DotNet;
using Nuke.Common.Tools.NerdbankGitVersioning;

public partial class Build
{
    [Parameter("DotNet Verbosity")] private readonly DotNetVerbosity DotNetVerbosity = DotNetVerbosity.quiet;

    //[Solution] private readonly Solution Solution;
    //[GitRepository] private readonly GitRepository GitRepository;
    [NerdbankGitVersioning] private readonly NerdbankGitVersioning Versioning;

    private readonly Paths Paths = new Paths(RootDirectory);

    public Target EnsureDirectories => _ => _
        .Executes(() => Paths.ArtifactsTests.CreateDirectory());

    public static int Main() => Execute<Build>(x => x.Default);
}
