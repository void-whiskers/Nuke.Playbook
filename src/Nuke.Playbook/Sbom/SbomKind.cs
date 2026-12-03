namespace Nuke.Playbook.Sbom;

/// <summary>Where a software bill of materials comes from, and so which folder of the build's temp directory it is written to.</summary>
public enum SbomKind
{
    /// <summary>Made from a .NET project's resolved dependencies, before it is packaged.</summary>
    DotNet,

    /// <summary>Made from a built Docker image, after it exists.</summary>
    Docker,
}
