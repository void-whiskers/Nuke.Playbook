#pragma warning disable MA0048 // File name must match type name: a set: three test classes for one feature (parser, creator, string quoting) grouped by topic
using System;
using System.IO.Abstractions.TestingHelpers;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Internal.AssemblyInfo;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests;

public sealed class AssemblyInfoParserTests : IDisposable
{
    private readonly TempRepository _repo = new();

    public void Dispose() => this._repo.Dispose();

    [Fact]
    public void CSharp_ReadsEveryAttribute()
    {
        this._repo.Fixture("DotNet/AssemblyInfo/CSharp");

        var info = AssemblyInfoParser.Parse(this._repo.FileSystem, this._repo.Root / "AssemblyInfo.cs");

        info.Title.Should().Be("Title");
        info.Description.Should().Be("Description");
        info.Company.Should().Be("Company");
        info.Product.Should().Be("Product", "the long form, System.Reflection.AssemblyProductAttribute, is read too");
        info.Copyright.Should().Be("Copyright");
        info.Trademark.Should().Be("Trademark");
        info.Configuration.Should().Be("Release");
        info.ComVisible.Should().BeTrue();
        info.ClsCompliant.Should().BeFalse();
        info.Identifier.Should().Be("11111111-2222-3333-4444-555555555555");
        info.AssemblyVersion.Should().Be("1.2.3.4");
        info.AssemblyFileVersion.Should().Be("1.2.3.5");
        info.AssemblyInformationalVersion.Should().Be("1.2.3-rc.1");
        info.InternalsVisibleTo.Should().Equal("Lib.Tests", "Lib.Other.Tests");
    }

    [Fact]
    public void VisualBasic_ReadsItsAttributes()
    {
        this._repo.Fixture("DotNet/AssemblyInfo/Vb");

        var info = AssemblyInfoParser.Parse(this._repo.FileSystem, this._repo.Root / "AssemblyInfo.vb");

        info.Title.Should().Be("Title");
        info.Company.Should().Be("Company");
        info.ComVisible.Should().BeTrue();
        info.AssemblyVersion.Should().Be("2.0.0.0");
        info.InternalsVisibleTo.Should().Equal("Lib.Tests");
    }

    [Fact]
    public void AFileWithNoAttributes_GivesDefaults()
    {
        this._repo.Fixture("DotNet/AssemblyInfo/Bare");

        var info = AssemblyInfoParser.Parse(this._repo.FileSystem, this._repo.Root / "AssemblyInfo.cs");

        info.AssemblyVersion.Should().Be("1.0.0.0");
        info.AssemblyFileVersion.Should().Be("1.0.0.0");
        info.AssemblyInformationalVersion.Should().Be("1.0.0.0");
        info.Title.Should().BeEmpty();
        info.Company.Should().BeEmpty();
        info.ComVisible.Should().BeFalse();
        info.ClsCompliant.Should().BeFalse();
        info.InternalsVisibleTo.Should().BeEmpty();
    }

    [Fact]
    public void AFileThatDoesNotExist_Throws()
    {
        var act = () => AssemblyInfoParser.Parse(this._repo.FileSystem, this._repo.Root / "Missing.cs");

        act.Should().Throw<Exception>().WithMessage("*does not exist*");
    }

    [Fact]
    public void WhatTheCreatorWrites_TheParserReadsBack()
    {
        var settings = new AssemblyInfoSettings
        {
            Title = "T",
            Description = "D",
            Company = "C",
            Product = "P",
            Copyright = "(c)",
            Trademark = "TM",
            Configuration = "Debug",
            Identifier = "aaaa",
            Version = "3.2.1.0",
            FileVersion = "3.2.1.9",
            InformationalVersion = "3.2.1-beta.9",
            ComVisible = true,
            ClsCompliant = true,
            InternalsVisibleTo = ["Tests", "More.Tests"],
        };

        AssemblyInfoCreator.Set(this._repo.FileSystem, this._repo.Root / "AssemblyInfo.cs", settings);
        var info = AssemblyInfoParser.Parse(this._repo.FileSystem, this._repo.Root / "AssemblyInfo.cs");

        info.Title.Should().Be("T");
        info.Description.Should().Be("D");
        info.Company.Should().Be("C");
        info.Product.Should().Be("P");
        info.Copyright.Should().Be("(c)");
        info.Trademark.Should().Be("TM");
        info.Configuration.Should().Be("Debug");
        info.Identifier.Should().Be("aaaa");
        info.AssemblyVersion.Should().Be("3.2.1.0");
        info.AssemblyFileVersion.Should().Be("3.2.1.9");
        info.AssemblyInformationalVersion.Should().Be("3.2.1-beta.9");
        info.ComVisible.Should().BeTrue();
        info.ClsCompliant.Should().BeTrue();
        info.InternalsVisibleTo.Should().Equal("Tests", "More.Tests");
    }
}

public class AssemblyInfoCreatorTests
{
    private static string Create(string file, AssemblyInfoSettings settings)
    {
        var fileSystem = new MockFileSystem();
        var path = (AbsolutePath)$"/out/{file}";
        fileSystem.Directory.CreateDirectory("/out");

        AssemblyInfoCreator.Set(fileSystem, path, settings);

        return fileSystem.File.ReadAllText(path);
    }

    private static AssemblyInfoSettings Full() => new()
    {
        Title = "T",
        Description = "D",
        Company = "C",
        Product = "P",
        Copyright = "(c)",
        Trademark = "TM",
        Configuration = "Release",
        Identifier = "guid",
        Version = "1.2.3.4",
        FileVersion = "1.2.3.5",
        InformationalVersion = "1.2.3-rc.1",
        ComVisible = true,
        ClsCompliant = false,
        InternalsVisibleTo = ["\"Tests\"", "Other"],
        CustomAttributes = [new AssemblyInfoCustomAttributeData { Name = "Foo", NameSpace = "My.Ns", Value = "bar" }],
        MetaDataAttributes = [new AssemblyInfoMetadataAttributeData { Key = "k", Value = "v" }],
    };

    [Fact]
    public void CSharp_WritesAnAutoGeneratedFileWithEveryAttribute()
    {
        var text = Create("AssemblyInfo.cs", Full());

        text.Should().StartWith("//------").And.Contain("// <auto-generated>").And.Contain("// </auto-generated>");
        text.Should().Contain("using System.Reflection;").And.Contain("using System.Runtime.InteropServices;")
            .And.Contain("using System;").And.Contain("using System.Runtime.CompilerServices;").And.Contain("using My.Ns;");
        text.Should().Contain("[assembly: AssemblyTitle(\"T\")]")
            .And.Contain("[assembly: AssemblyDescription(\"D\")]")
            .And.Contain("[assembly: AssemblyCompany(\"C\")]")
            .And.Contain("[assembly: AssemblyProduct(\"P\")]")
            .And.Contain("[assembly: AssemblyCopyright(\"(c)\")]")
            .And.Contain("[assembly: AssemblyTrademark(\"TM\")]")
            .And.Contain("[assembly: AssemblyConfiguration(\"Release\")]")
            .And.Contain("[assembly: Guid(\"guid\")]")
            .And.Contain("[assembly: AssemblyVersion(\"1.2.3.4\")]")
            .And.Contain("[assembly: AssemblyFileVersion(\"1.2.3.5\")]")
            .And.Contain("[assembly: AssemblyInformationalVersion(\"1.2.3-rc.1\")]")
            .And.Contain("[assembly: ComVisible(true)]")
            .And.Contain("[assembly: CLSCompliant(false)]");
        text.Should().Contain("[assembly: InternalsVisibleTo(\"Tests\")]", "an already quoted name is not quoted twice")
            .And.Contain("[assembly: InternalsVisibleTo(\"Other\")]");
        text.Should().Contain("// Custom Attributes").And.Contain("[assembly: Foo(\"bar\")]");
        text.Should().Contain("// Metadata Attributes").And.Contain("[assembly: AssemblyMetadata(\"k\", \"v\")]");
    }

    [Fact]
    public void VisualBasic_WritesItsOwnSyntax()
    {
        var text = Create("AssemblyInfo.vb", Full());

        text.Should().StartWith("'------").And.Contain("' <auto-generated>");
        text.Should().Contain("Imports System.Reflection")
            .And.Contain("<Assembly: AssemblyTitle(\"T\")>")
            .And.Contain("<Assembly: ComVisible(True)>")
            .And.Contain("<Assembly: CLSCompliant(False)>")
            .And.Contain("<Assembly: InternalsVisibleTo(\"Tests\")>")
            .And.Contain("<Assembly: Foo(\"bar\")>")
            .And.Contain("<Assembly: AssemblyMetadata(\"k\", \"v\")>");
    }

    [Fact]
    public void SettingsLeftOut_AreNotWritten()
    {
        var text = Create("AssemblyInfo.cs", new AssemblyInfoSettings { Title = "Only" });

        text.Should().Contain("AssemblyTitle(\"Only\")");
        text.Should().NotContain("AssemblyCompany").And.NotContain("ComVisible").And.NotContain("InternalsVisibleTo")
            .And.NotContain("Custom Attributes").And.NotContain("Metadata Attributes");
    }

    [Fact]
    public void CustomAttributeValues_AreWrittenAsTheirKind()
    {
        var settings = new AssemblyInfoSettings
        {
            CustomAttributes =
            [
                new AssemblyInfoCustomAttributeData { Name = "Quoted", NameSpace = "N", Value = "a\"b" },
                new AssemblyInfoCustomAttributeData { Name = "Raw", NameSpace = "N", Value = "typeof(X)", UseRawValue = true },
                new AssemblyInfoCustomAttributeData { Name = "Flag", NameSpace = "N", Value = true },
                new AssemblyInfoCustomAttributeData { Name = "Count", NameSpace = "N", Value = 5 },
                new AssemblyInfoCustomAttributeData { Name = "Blank", NameSpace = "N", Value = " " },
            ],
        };

        var text = Create("AssemblyInfo.cs", settings);

        text.Should().Contain("[assembly: Quoted(\"a\\\"b\")]")
            .And.Contain("[assembly: Raw(typeof(X))]")
            .And.Contain("[assembly: Flag(true)]")
            .And.Contain("[assembly: Count(5)]")
            .And.Contain("[assembly: Blank()]");
    }

    [Fact]
    public void AnExistingFile_IsReplacedNotAppendedTo()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory("/out");
        var path = (AbsolutePath)"/out/AssemblyInfo.cs";

        AssemblyInfoCreator.Set(fileSystem, path, new AssemblyInfoSettings { Title = "First" });
        AssemblyInfoCreator.Set(fileSystem, path, new AssemblyInfoSettings { Title = "Second" });

        var text = fileSystem.File.ReadAllText(path);
        text.Should().Contain("Second").And.NotContain("First");
    }
}

public class StringQuotingTests
{
    [Theory]
    [InlineData("abc", "\"abc\"")]
    [InlineData("\"abc\"", "\"abc\"")]
    [InlineData("", "\"\"")]
    public void Quote_AddsQuotesOnlyWhenTheyAreNotThere(string value, string expected)
    {
        value.Quote().Should().Be(expected);
    }

    [Theory]
    [InlineData("\"abc\"", "abc")]
    [InlineData("abc", "abc")]
    [InlineData("\"abc", "\"abc")]
    public void UnQuote_RemovesQuotesOnlyWhenBothAreThere(string value, string expected)
    {
        value.UnQuote().Should().Be(expected);
    }
}
