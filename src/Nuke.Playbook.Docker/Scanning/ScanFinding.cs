namespace Nuke.Playbook.Docker.Scanning;

/// <summary>One vulnerability a scanner found in one package of an image.</summary>
/// <param name="Id">The identifier of the vulnerability, such as a CVE number.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Package">The package it was found in.</param>
/// <param name="PackageVersion">The version of the package.</param>
/// <param name="FixedIn">The version that fixes it, when there is one.</param>
public sealed record ScanFinding(string Id, Severity Severity, string Package, string PackageVersion, string? FixedIn);
