using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.Docker.Grype.Cli.Internal;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Extension;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Docker.Grype;

/// <summary>
/// Scans the docker images a build makes for vulnerabilities with Grype, from its official image. CI always scans; a local build only does with
/// <c>--localDockerScan</c>. What is found is reported, and fails the build when <c>DockerScanFailOn</c> says which severity does.
/// </summary>
public interface IGrypeScanning : IDocker, IPlaybookPlugin<IGrypeScanning>
{
    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's public face")]
    void IPlaybookPlugin<IGrypeScanning>.Register(Container container, IPluginContext pluginContext)
    {
        // one for the build: it has its own copy of the vulnerability database, which it removes at the end
        container.RegisterSingleton<IGrypeCli, GrypeCli>();
        container.Collection.Append<IDockerScanner, GrypeScanner>();
        Log.Debug("Grype scanner registered");
    }
}
