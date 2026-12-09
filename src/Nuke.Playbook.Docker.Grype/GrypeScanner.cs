using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.Docker.Scanning;

namespace Nuke.Playbook.Docker.Grype;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class GrypeScanner : IDockerScanner
{
    private readonly IGrypeCli _cli;

    public GrypeScanner(IGrypeCli cli)
    {
        this._cli = cli;
    }

    public string Name => "Grype";

    public ScanResult Scan(ImageToScan image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var report = this._cli.Scan(image.Archive);
        return new ScanResult(this.Name, image.Image, GrypeReport.Parse(report)) { Report = report };
    }
}
