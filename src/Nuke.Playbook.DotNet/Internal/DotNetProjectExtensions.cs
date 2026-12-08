using System.Collections;
using System.IO.Abstractions;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Internal.AssemblyInfo;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.File.Registry;
using Serilog;

namespace Nuke.Playbook.DotNet.Internal;

internal static class DotNetProjectExtensions
{
    public static void SetVersioningAttributes(this DotnetCompilation action,
        IFileSystem fileSystem,
        IFileRegistry fileRegistry,
        IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(fileRegistry);
        if (action.IsLegacyProject())
        {
            action.HandleLegacyProject(fileSystem, fileRegistry, values);
        }
        else
        {
            action.HandleSdkProject(fileSystem, fileRegistry, values);
        }
    }

    private static bool IsLegacyProject(this DotnetCompilation component)
    {
        var doc = XDocument.Load(component.ProjectFile);
        var project = doc.Root;

        // no sdk attr or node == legacy project
        return project?.Attribute("Sdk") == null && project?.Elements("Sdk").Any() == false;
    }


    private static void HandleLegacyProject(this DotnetCompilation component,
        IFileSystem fileSystem,
        IFileRegistry fileRegistry,
        IReadOnlyDictionary<string, string> values)
    {
        //update AssemblyInfo.(cs|vb) for each project
        SetAssemblyInfo(fileSystem, fileRegistry, component.ProjectFile, values["FileVersion"], values["InformationalVersion"], values["AssemblyVersion"]);
    }

    private static void HandleSdkProject(this DotnetCompilation component,
        IFileSystem fileSystem,
        IFileRegistry fileRegistry,
        IReadOnlyDictionary<string, string> values)
    {
        var document = XDocument.Load(component.ProjectFile, LoadOptions.PreserveWhitespace);

        const string projectPath = "/Project";
        const string parentPath = "/Project/PropertyGroup";

        // a project can have several property groups (a conditional one for Release, say): the versions go in the first
        var parentNode = GetElements(document, parentPath).FirstOrDefault();

        if (parentNode == null)
        {
            var projectNode = GetElements(document, projectPath).SingleOrDefault()
                              ?? throw new BuildConfigurationException($"Cannot find <Project> node in project file '{component.ProjectFile}'");
            parentNode = new XElement("PropertyGroup");
            projectNode.Add(parentNode);
        }

        foreach (var (attributeName, attributeValue) in values)
        {
            var childNode = parentNode.Element(attributeName);

            if (childNode == null)
            {
                parentNode.Add(new XElement(attributeName, attributeValue));
            }
            else
            {
                childNode.SetValue(attributeValue);
            }
        }

        var writerSettings = new XmlWriterSettings
        { OmitXmlDeclaration = document.Declaration == null, Encoding = Encoding.UTF8, Indent = true };
        var origProjectFile = fileSystem.File.ReadAllText(component.ProjectFile);
        using var xmlWriter = XmlWriter.Create(component.ProjectFile, writerSettings);
        document.Save(xmlWriter);
        fileRegistry.FileModified(component.ProjectFile, origProjectFile);
    }

    private static IReadOnlyCollection<XElement> GetElements(
        XDocument document,
        string xpath)
    {
        var objects = ((IEnumerable)document.XPathEvaluate(xpath)).Cast<XObject>().ToList();
        return objects.OfType<XElement>().ToList().AsReadOnly();
    }

    public static void AddRange<T>(this ICollection<T> source, IEnumerable<T> additions)
    {
        ArgumentNullException.ThrowIfNull(additions);
        ArgumentNullException.ThrowIfNull(source);
        foreach (var addition in additions)
        {
            source.Add(addition);
        }
    }

    private static void SetAssemblyInfo(IFileSystem fileSystem, IFileRegistry fileRegistry, AbsolutePath projectFile, string fileVersion, string informationalVersion, string assemblyVersion)
    {
        AbsolutePath assemblyInfoFile;
        if (projectFile.ToString().EndsWith(".vbproj", StringComparison.InvariantCultureIgnoreCase))
        {
            assemblyInfoFile = projectFile.Parent / "Properties" / "AssemblyInfo.vb";
        }
        else if (projectFile.ToString().EndsWith(".csproj", StringComparison.InvariantCultureIgnoreCase))
        {
            assemblyInfoFile = projectFile.Parent / "Properties" / "AssemblyInfo.cs";
        }
        else
        {
            Log.Warning("We don't support setting assembly info for fs projects at the moment {0}", projectFile);
            return;
        }

        AssemblyInfoParseResult assemblyInfo;

        if (fileSystem.File.Exists(assemblyInfoFile))
        {
            assemblyInfo = AssemblyInfoParser.Parse(fileSystem, assemblyInfoFile);
        }
        else
        {
            throw new BuildConfigurationException($"Expecting project {projectFile} to have an assembly info file: {assemblyInfoFile}");
        }

        var origAssemblyInfo = fileSystem.File.ReadAllText(assemblyInfoFile);

        AssemblyInfoCreator.Set(fileSystem, assemblyInfoFile, new AssemblyInfoSettings
        {
            FileVersion = fileVersion,
            InformationalVersion = informationalVersion,
            Version = assemblyVersion,
            ClsCompliant = assemblyInfo.ClsCompliant,
            ComVisible = assemblyInfo.ComVisible,
            InternalsVisibleTo = assemblyInfo.InternalsVisibleTo,
            Configuration = assemblyInfo.Configuration,
            Company = assemblyInfo.Company,
            Copyright = assemblyInfo.Copyright,
            Description = assemblyInfo.Description,
            Identifier = assemblyInfo.Identifier,
            Product = assemblyInfo.Product,
            Title = assemblyInfo.Title,
            Trademark = assemblyInfo.Trademark
        });

        fileRegistry.FileModified(assemblyInfoFile, origAssemblyInfo);
    }
}
