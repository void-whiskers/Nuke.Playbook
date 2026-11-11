namespace Nuke.Playbook.Versioning;

internal static class VersionExtensions
{
    public static Version ApplyBump(this Version version, VersionBump bump)
    {
        ArgumentNullException.ThrowIfNull(version);
        return bump switch
        {
            VersionBump.Major => version.Change(major: version.Major + 1, minor: 0, patch: 0),
            VersionBump.Minor => version.Change(minor: version.Minor + 1, patch: 0),
            VersionBump.Patch => version.Change(patch: version.Patch + 1),
            _ => version
        };
    }
}
