namespace Nuke.Playbook.Versioning;

public record BuildNumberData(string BuildNumber, string? PreRelease, VersionBump Bump, BuildType BuildType);
