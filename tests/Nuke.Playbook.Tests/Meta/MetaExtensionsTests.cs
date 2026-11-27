using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions.TestingHelpers;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Meta;
using Tommy;

namespace Nuke.Playbook.Tests.Meta;

// The helpers every plugin reads its meta file with: missing keys, the wrong kind of value, case, defaults.
public class MetaExtensionsTests
{
    [SuppressMessage("Performance", "CA1515", Justification = "Used as a parameter of public test methods, so it has to be public")]
    public enum Colour
    {
        Red,
        Green,
    }

    private static ParsedMetaFile File(string toml, string folder = "src/Thing")
    {
        var path = (AbsolutePath)$"/repo/{folder}/build.toml";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(path, new MockFileData(toml));
        return (ParsedMetaFile)MetaFile.Parse(fileSystem, path);
    }

    // ---- tables ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void HasTable_AndHasAllTables_LookAtTheTopLevelTables()
    {
        var file = File("[package]\nx = 1\n[paket]\ny = 2\n");

        file.HasTable("package").Should().BeTrue();
        file.HasTable("docker").Should().BeFalse();
        file.HasAllTables("package", "paket").Should().BeTrue();
        file.HasAllTables("package", "docker").Should().BeFalse();
    }

    [Fact]
    public void WithTable_AndWithAllTables_KeepOnlyTheFilesThatHaveThem()
    {
        var withBoth = File("[a]\n[b]\n", "src/Both");
        var withA = File("[a]\n", "src/A");
        var files = new[] { withBoth, withA };

        files.WithTable("b").Should().Equal(withBoth);
        files.WithAllTables("a", "b").Should().Equal(withBoth);
        files.WithAllTables("a").Should().Equal(withBoth, withA);
    }

    // ---- enums -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Green", Colour.Green)]
    [InlineData("green", Colour.Green)]
    [InlineData("RED", Colour.Red)]
    public void GetEnum_ParsesTheNameWhateverItsCase(string value, Colour expected)
    {
        File($"colour = '{value}'").Data.GetEnum<Colour>("colour").Should().Be(expected);
    }

    [Theory]
    [InlineData("colour = 'Blue'")]
    [InlineData("other = 'Red'")]
    public void GetEnum_ForAnUnknownNameOrAMissingKey_IsNull(string toml)
    {
        File(toml).Data.GetEnum<Colour>("colour").Should().BeNull();
    }

    [Fact]
    public void GetEnum_OfSomethingThatIsNotAnEnum_Throws()
    {
        var act = () => File("x = 'y'").Data.GetEnum<int>("x");

        act.Should().Throw<InvalidOperationException>().WithMessage("typeof(T) must be an enum");
    }

    [Fact]
    public void GetEnumOrCustomString_GivesTheEnumWhenItIsOne_AndTheTextWhenItIsNot()
    {
        File("x = 'Green'").Data.GetEnumOrCustomString<Colour>("x").Should().Be((Colour.Green, null));
        File("x = 'Mauve'").Data.GetEnumOrCustomString<Colour>("x").Should().Be((null, "Mauve"));
        File("y = 'Mauve'").Data.GetEnumOrCustomString<Colour>("x").Should().Be((null, null));
    }

    [Fact]
    public void GetEnumOrDefault_FallsBackWhenTheValueIsNotOneOfThem()
    {
        File("x = 'Green'").Data.GetEnumOrDefault("x", Colour.Red).Should().Be(Colour.Green);
        File("x = 'Mauve'").Data.GetEnumOrDefault("x", Colour.Red).Should().Be(Colour.Red);
    }

    // ---- scalars ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void GetString_ReadsTheValue_OrFallsBackToTheDefault()
    {
        var data = File("name = 'thing'").Data;

        data.GetString("name").Should().Be("thing");
        data.GetString("other").Should().BeNull();
        data.GetString("other", "fallback").Should().Be("fallback");
        data.GetString("name", "fallback").Should().Be("thing");
    }

    [Fact]
    public void GetInt_ReadsTheValue_OrFallsBackToTheDefault()
    {
        var data = File("count = 3").Data;

        data.GetInt("count").Should().Be(3);
        data.GetInt("other").Should().BeNull();
        data.GetInt("other", 7).Should().Be(7);
        data.GetInt("count", 7).Should().Be(3);
    }

    [Fact]
    public void GetBool_ReadsTheValue_OrFallsBackToTheDefault()
    {
        var data = File("on = true\noff = false").Data;

        data.GetBool("on").Should().BeTrue();
        data.GetBool("off").Should().BeFalse();
        data.GetBool("other").Should().BeNull();
        data.GetBool("other", true).Should().BeTrue();
        data.GetBool("off", true).Should().BeFalse();
    }

    // ---- lists -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void GetStringList_ReadsTheStrings()
    {
        File("items = ['a', 'b']").Data.GetStringList("items").Should().Equal("a", "b");
    }

    [Theory]
    [InlineData("other = ['a']")]
    [InlineData("items = []")]
    [InlineData("items = [1, 2]")]
    public void GetStringList_WhenMissingEmptyOrNotStrings_IsNull(string toml)
    {
        File(toml).Data.GetStringList("items").Should().BeNull();
    }

    [Fact]
    public void GetStringList_WithADefault_UsesItOnlyWhenThereIsNoList()
    {
        string[] fallback = ["x"];

        File("items = ['a']").Data.GetStringList("items", fallback).Should().Equal("a");
        File("other = 1").Data.GetStringList("items", fallback).Should().Equal("x");
    }

    [Fact]
    public void GetCollection_MapsEachItem_DroppingTheOnesTheMappingReturnsNullFor()
    {
        var data = File("[[job]]\nname = 'a'\n[[job]]\nname = 'skip'\n[[job]]\nname = 'c'\n").Data;

        data.GetCollection("job", n => string.Equals(n.GetString("name"), "skip", StringComparison.Ordinal) ? null : n.GetString("name")).Should().Equal("a", "c");
        data.GetCollection("none", n => n.GetString("name")).Should().BeEmpty();
    }

    [Fact]
    public void GetCollection_FromASingleKeyAndAnArray_GivesBoth()
    {
        var data = File("[one]\nname = 'solo'\n[[many]]\nname = 'a'\n[[many]]\nname = 'b'\n").Data;

        data.GetCollection("one", "many", n => n.GetString("name")!).Should().Equal("solo", "a", "b");
        data.GetCollection("one", "nothing", n => n.GetString("name")!).Should().Equal("solo");
        data.GetCollection("nothing", "many", n => n.GetString("name")!).Should().Equal("a", "b");
        data.GetCollection("nothing", "nowhere", n => n.GetString("name")!).Should().BeEmpty();
    }

    [Fact]
    public void GetCollectionBeginningWith_MapsEveryKeyWithThePrefix_WhateverItsCase()
    {
        var data = File("[job-a]\nx = 1\n[JOB-b]\nx = 2\n[other]\nx = 3\n").Data;
        var folder = (AbsolutePath)"/repo/src/Thing";

        var found = data.GetCollectionBeginningWith("job-", folder, (dir, key, node) => $"{dir.Name}:{key}:{node.GetInt("x")}");

        found.Should().Equal("Thing:job-a:1", "Thing:JOB-b:2");
    }

    // ---- nodes -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Get_MapsTheNodeUnderTheKey_AndIsNullWithoutOne()
    {
        var data = File("[sql]\ndialect = 'Postgres'\n").Data;

        data.Get("sql", n => n.GetString("dialect")).Should().Be("Postgres");
        data.Get("docker", n => n.GetString("dialect")).Should().BeNull();
        data.Get("sql", n => n.GetInt("missing")).Should().BeNull();

        ((TomlNode?)null).Get("sql", n => n.GetString("dialect")).Should().BeNull();
        ((TomlNode?)null).Get("sql", n => n.GetInt("missing")).Should().BeNull();
    }
}
