using System.Collections.Generic;
using Nuke.Common.IO;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Harness.Fakes;

/// <summary>Answers a scan with the report a test gives it, rather than running Grype.</summary>
internal sealed class FakeGrypeCli : IGrypeCli
{
    public string Report { get; set; } = """{"matches":[]}""";

    public List<string> Scanned { get; } = [];

    public string Scan(AbsolutePath archive)
    {
        this.Scanned.Add(archive.Name);
        FakeLog.Did("grype", $"scan {archive.Name}");
        return this.Report;
    }
}
