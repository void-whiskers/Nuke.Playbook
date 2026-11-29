using Nuke.Common;
using Nuke.Common.Utilities;

namespace Nuke.Playbook.Versioning;

public static class VersioningExtensions
{
    public static int Digits(this int n)
    {
        if (n < 10)
            return 1;
        if (n < 100)
            return 2;
        if (n < 1_000)
            return 3;
        if (n < 10_000)
            return 4;
        if (n < 100_000)
            return 5;
        if (n < 1_000_000)
            return 6;
        if (n < 10_000_000)
            return 7;
        if (n < 100_000_000)
            return 8;
        if (n < 1_000_000_000)
            return 9;
        return 10;
    }

    public static BuildNumberData CalculateBuildVersion(this PrInfo prInfo, BuildNumberData data, Version latestReleasedVersion, string baseBranch)
    {
        ArgumentNullException.ThrowIfNull(prInfo);
        ArgumentNullException.ThrowIfNull(data);
        var preRelease = $"pull-{prInfo.PrId}";
        var bump = data.Bump;
        var type = BuildType.PullRequest;
        var buildNumber = prInfo.BuildNumber;

        if (prInfo.Target.Contains("release-", StringComparison.Ordinal))
        {
            // pr targets a release branch
            if (Version.TryParse(prInfo.Target.TrimStart("release-"),
                    out var releaseVersion))
            {
                var diff = latestReleasedVersion | releaseVersion;
                if (diff.HasValue)
                {
                    bump = diff.Value;
                }
            }
        }
        else if (string.Equals(prInfo.Target, baseBranch, StringComparison.OrdinalIgnoreCase))
        {
            Assert.True(prInfo.Source.StartsWith("release-", StringComparison.InvariantCultureIgnoreCase), $"Expected PR targeting {baseBranch} to come from a release branch only.");
            if (Version.TryParse(prInfo.Source.TrimStart("release-"), out var releaseVersion))
            {
                var diff = latestReleasedVersion | releaseVersion;
                if (diff.HasValue)
                {
                    bump = diff.Value;
                    type = BuildType.VersioningPullRequest;
                    preRelease = "versioning";
                    buildNumber = string.Empty;
                }
            }
        }

        return new BuildNumberData(PreRelease: preRelease, Bump: bump, BuildType: type, BuildNumber: buildNumber);
    }
}
