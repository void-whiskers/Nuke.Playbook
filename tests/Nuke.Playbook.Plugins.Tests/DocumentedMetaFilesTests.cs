using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Plugins.Tests;

// The documentation shows meta files. A snippet that stopped being valid TOML, or names a table no plugin reads, would mislead the people it is for, so each
// one is run through the real discovery and checked against the tables the plugins document.
public class DocumentedMetaFilesTests
{
    private static readonly string[] _knownTables = ["package", "dotnet", "paket", "docker", "sql", "ef", "octopus", "coverage"];

    private static readonly Regex _tomlBlock = new("```toml\\r?\\n(?<snippet>.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    public static TheoryData<string> Snippets()
    {
        var data = new TheoryData<string>();
        foreach (var snippet in FindSnippets())
        {
            data.Add(snippet);
        }

        return data;
    }

    private static IEnumerable<string> FindSnippets()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nuke.Playbook.sln")))
        {
            root = root.Parent;
        }

        if (root == null)
        {
            throw new InvalidOperationException("The repository root (the folder holding Nuke.Playbook.sln) was not found above the test output.");
        }

        var documents = Directory.GetFiles(Path.Combine(root.FullName, "docs"), "*.md").Append(Path.Combine(root.FullName, "README.md"));
        return documents.SelectMany(path => _tomlBlock.Matches(System.IO.File.ReadAllText(path)).Select(match => match.Groups["snippet"].Value)).ToArray();
    }

    [Fact]
    public void TheDocumentationHasMetaFileExamples()
    {
        FindSnippets().Should().HaveCountGreaterThan(5, "the examples are found by their fence; if this fails the search broke, not the documentation");
    }

    [Theory]
    [MemberData(nameof(Snippets))]
    public void EveryMetaFileExampleInTheDocumentation_IsValidAndNamesOnlyTablesThePluginsRead(string snippet)
    {
        var harness = new MetaHarness().With("example/build.toml", snippet);

        var tables = harness.ContextOf("example").File.Data.Keys.ToArray();

        tables.Should().NotBeEmpty("an example with no table is not a meta file");
        tables.Should().OnlyContain(table => _knownTables.Contains(table), $"the tables the plugins read are {string.Join(", ", _knownTables)}");
    }
}
