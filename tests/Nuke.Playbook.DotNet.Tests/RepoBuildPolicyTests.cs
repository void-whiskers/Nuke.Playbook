using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using AwesomeAssertions;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests;

// The warning policy is MSBuild configuration in the repo's Directory.Build.props, so nothing else would notice it being edited away: every warning
// fails the build, except deprecation, so a release can ship [Obsolete("msg")] as a warning and a later one [Obsolete("msg", true)] as an error.
// DotNetCli.Build no longer sets any of this, and consumer repos only get it from their own props file (issue #16).
public class RepoBuildPolicyTests
{
    private static readonly string[] _deprecationWarnings = ["CS0618", "CS0612", "CS0672"];

    private static string PropertyValue(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !System.IO.File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
        {
            directory = directory.Parent;
        }

        if (directory == null)
        {
            throw new InvalidOperationException("The tests run somewhere under the repo, so a Directory.Build.props should be above them.");
        }

        var props = XDocument.Load(Path.Combine(directory.FullName, "Directory.Build.props"));
        return string.Join(';', props.Descendants(name).Select(e => e.Value));
    }

    [Fact]
    public void EveryWarning_IsAnError()
    {
        PropertyValue("TreatWarningsAsErrors").Should().Be("true");
    }

    [Theory]
    [InlineData("CS0618")] // a use of a member marked [Obsolete("msg")]
    [InlineData("CS0612")] // a use of a member marked [Obsolete] with no message
    [InlineData("CS0672")] // an override of an obsolete member
    public void ADeprecationWarning_StaysAWarning(string code)
    {
        PropertyValue("WarningsNotAsErrors").Split(';').Should().Contain(code);
    }

    [Fact]
    public void OnlyTheDeprecationWarnings_AreExcludedFromTheErrors()
    {
        // the value starts from whatever was already there ($(WarningsNotAsErrors);...), which is not a code
        PropertyValue("WarningsNotAsErrors").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(code => !code.StartsWith("$(", StringComparison.Ordinal)).Should().BeEquivalentTo(_deprecationWarnings,
            "[Obsolete(msg, true)] is CS0619, which must stay an error, and no other warning may be waved through");
    }
}
