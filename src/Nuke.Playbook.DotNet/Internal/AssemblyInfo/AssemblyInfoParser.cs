using System.Globalization;
using System.IO.Abstractions;
using System.Text.RegularExpressions;
using Nuke.Common.IO;
using Nuke.Playbook.Exceptions;

namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal static class AssemblyInfoParser
{
    private const string CSharpNonQuotedPattern = @"^\s*\[assembly: (?:System\.Reflection\.)?{0}(?:Attribute)? ?\((?<attributeValue>.*)\)";
    private const string CSharpQuotedPattern = @"^\s*\[assembly: (?:System\.Reflection\.)?{0}(?:Attribute)? ?\(\s*""(?<attributeValue>.*)""\s*\)";
    private const string VbNonQuotedPattern = @"^\s*\<Assembly: (?:System\.Reflection\.)?{0}(?:Attribute)? ?\((?<attributeValue>.*)\)";
    private const string VbQuotedPattern = @"^\s*\<Assembly: (?:System\.Reflection\.)?{0}(?:Attribute)? ?\(\s*""(?<attributeValue>.*)""\s*\)";
    private const string DefaultVersion = "1.0.0.0";

    public static AssemblyInfoParseResult Parse(IFileSystem fileSystem, AbsolutePath assemblyInfoPath)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(assemblyInfoPath);
        string nonQuotedPattern = CSharpNonQuotedPattern;
        string quotedPattern = CSharpQuotedPattern;

        if (!fileSystem.File.Exists(assemblyInfoPath))
        {
            const string format = "Assembly info file '{0}' does not exist.";
            var message = string.Format(CultureInfo.InvariantCulture, format, assemblyInfoPath);
            throw new BuildConfigurationException(message);
        }

        if (assemblyInfoPath.ToString().EndsWith(".vb", StringComparison.InvariantCultureIgnoreCase))
        {
            nonQuotedPattern = VbNonQuotedPattern;
            quotedPattern = VbQuotedPattern;
        }

        var content = fileSystem.File.ReadAllText(assemblyInfoPath);
        return new AssemblyInfoParseResult(
            ParseSingle(nonQuotedPattern, "CLSCompliant", content),
            ParseSingle(quotedPattern, "AssemblyCompany", content),
            ParseSingle(nonQuotedPattern, "ComVisible", content),
            ParseSingle(quotedPattern, "AssemblyConfiguration", content),
            ParseSingle(quotedPattern, "AssemblyCopyright", content),
            ParseSingle(quotedPattern, "AssemblyDescription", content),
            ParseSingle(quotedPattern, "AssemblyFileVersion", content) ?? DefaultVersion,
            ParseSingle(quotedPattern, "Guid", content),
            ParseSingle(quotedPattern, "AssemblyInformationalVersion", content) ?? DefaultVersion,
            ParseSingle(quotedPattern, "AssemblyProduct", content),
            ParseSingle(quotedPattern, "AssemblyTitle", content),
            ParseSingle(quotedPattern, "AssemblyTrademark", content),
            ParseSingle(quotedPattern, "AssemblyVersion", content) ?? DefaultVersion,
            ParseMultiple(quotedPattern, "InternalsVisibleTo", content));
    }

    private static string? ParseSingle(string pattern, string attributeName, string content)
    {
        return ParseMultiple(pattern, attributeName, content).SingleOrDefault();
    }

    private static IEnumerable<string> ParseMultiple(string pattern, string attributeName, string content)
    {
        var regex = new Regex(string.Format(CultureInfo.InvariantCulture, pattern, attributeName), RegexOptions.Multiline, TimeSpan.FromSeconds(1));
        foreach (Match match in regex.Matches(content))
        {
            if (match.Groups.Count > 0)
            {
                var value = match.Groups["attributeValue"].Value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    yield return value;
                }
            }
        }
    }
}
