namespace Nuke.Playbook.Versioning;

public record VersionSet
{
    public required Version Original { get; init; }
    public required Version? Updated { get; init; }

    public Version VersionAtBuildTime => this.Updated ?? this.Original;

    public bool HasChanged => this.Updated != null;

    public VersionBump? Diff => this.Original | this.VersionAtBuildTime;
}
