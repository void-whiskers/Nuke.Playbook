using System.Diagnostics.CodeAnalysis;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.DotNet;

namespace Nuke.Playbook.Nuget.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class NugetPushCli : INugetPushCli
{
    public void Push(IReadOnlyCollection<AbsolutePath> packages, string? feed, string? token)
    {
        DotNetTasks.DotNetNuGetPush(cfg =>
            cfg
                .SetSource(feed)
                .SetApiKey(token)
                .SetSkipDuplicate(true)
                .CombineWith(packages, (c, p) => c
                    .SetTargetPath(p))
        );
    }
}
