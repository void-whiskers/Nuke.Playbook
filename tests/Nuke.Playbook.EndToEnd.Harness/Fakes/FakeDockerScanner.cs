using System.Collections.Generic;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Harness.Fakes;

/// <summary>A scanner that finds what the test says it finds in every image.</summary>
internal sealed class FakeDockerScanner : IDockerScanner
{
    private readonly ScanFinding[] _findings;

    public FakeDockerScanner(string name = "fake-scanner", params ScanFinding[] findings)
    {
        this.Name = name;
        this._findings = findings;
    }

    public string Name { get; }

    /// <summary>The images it was asked to scan.</summary>
    public List<string> Scanned { get; } = [];

    public ScanResult Scan(ImageToScan image)
    {
        this.Scanned.Add(image.Image);
        FakeLog.Did("scanner", $"scan {image.Image}");
        return new ScanResult(this.Name, image.Image, this._findings);
    }
}
