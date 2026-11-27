using System;
using System.Collections.Generic;
using AwesomeAssertions;
using Nuke.Playbook.Paket.Template;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Tests;

public class PaketDependencyResolverTests
{
    private static readonly Dictionary<string, Version> _repoVersions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Nuke.Playbook.Generators"] = new Version(1, 4, 0, "dev.12"),
    };

    [Fact]
    public void BarePackageBuiltInThisRepo_TakesAKeepMajorRangeFromTheVersionThisBuildCalculated()
    {
        var resolved = PaketDependencyResolver.Resolve(["Nuke.Playbook.Generators"], _repoVersions);

        resolved.Should().Equal("Nuke.Playbook.Generators >= 1.4.0-dev.12 < 2.0.0");
    }

    [Fact]
    public void BarePackageFromElsewhere_TakesTheLockedVersion()
    {
        var resolved = PaketDependencyResolver.Resolve(["Newtonsoft.Json"], _repoVersions);

        resolved.Should().Equal("Newtonsoft.Json LOCKEDVERSION");
    }

    [Fact]
    public void EntryWithAnExplicitConstraint_IsLeftAlone()
    {
        var resolved = PaketDependencyResolver.Resolve(["Nuke.Playbook.Generators ~> 1.0", "Newtonsoft.Json >= 13.0"], _repoVersions);

        resolved.Should().Equal("Nuke.Playbook.Generators ~> 1.0", "Newtonsoft.Json >= 13.0");
    }

    [Fact]
    public void RepoPackageLookup_IgnoresCase()
    {
        var resolved = PaketDependencyResolver.Resolve(["nuke.playbook.generators"], _repoVersions);

        resolved.Should().Equal("nuke.playbook.generators >= 1.4.0-dev.12 < 2.0.0");
    }
}
