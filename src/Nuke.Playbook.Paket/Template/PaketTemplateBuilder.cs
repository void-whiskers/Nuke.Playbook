using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Abstractions;
using System.Text;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.File.Content;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Paket.Action;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Template;

internal sealed class PaketTemplateBuilder : IPaketTemplateBuilder
{
    private readonly List<string> _baseDeps = new();
    private readonly List<string> _baseFiles = new();
    private readonly List<string> _baseOptions = new();
    private readonly IFileRegistry _fileRegistry;
    private readonly IFileSystem _fileSystem;
    private readonly IReadOnlyCollection<string> _metaDeps;
    private readonly IReadOnlyCollection<string> _metaFiles;
    private readonly IReadOnlyCollection<string> _metaOptions;
    private readonly AbsolutePath _packageRoot;
    private readonly IReadOnlyDictionary<string, Version> _repoVersions;
    private readonly TemplateType _templateType;
    private string? _packageAuthor;
    private string? _packageDescription;
    private string? _packageName;
    private Version? _packageVersion;
    private AbsolutePath _templatePath;

    internal PaketTemplateBuilder(VersionedBuildItem<PaketFile> item, PaketFile package, IFileRegistry fileRegistry, IFileSystem fileSystem,
        IReadOnlyDictionary<string, Version> repoVersions)
    {
        this._repoVersions = repoVersions;
        this._fileSystem = fileSystem;
        this._packageRoot = item.ItemFolder;
        this._fileRegistry = fileRegistry;
        this._templateType = package.TemplateType;
        this._templatePath = this._packageRoot / "paket.template";

        this._metaFiles = package.Files;
        this._metaDeps = package.Dependencies;
        this._metaOptions = package.Options;
        this._packageDescription = package.Description;
        this._packageName = item.Name;
        this._packageAuthor = package.Author;
    }

    internal TemplateType TemplateType => this._templateType;

    IPaketTemplateBuilder IPaketTemplateBuilder.WithSubPath(string subPath)
    {
        this._templatePath = this._packageRoot / subPath / "paket.template";
        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithDesciption(string desc)
    {
        if (this._templateType == TemplateType.Project)
        {
            throw new InvalidOperationException("Cannot set description for project template.");
        }

        this._packageDescription = desc;
        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithName(string name)
    {
        if (this._templateType == TemplateType.Project)
        {
            throw new InvalidOperationException("Cannot set name for project template.");
        }

        this._packageName = name;
        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithAuthor(string author)
    {
        if (this._templateType == TemplateType.Project)
        {
            throw new InvalidOperationException("Cannot set author for project template.");
        }

        this._packageAuthor = author;
        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithVersion(Version version)
    {
        if (this._templateType == TemplateType.Project)
        {
            throw new InvalidOperationException("Cannot set version for project template.");
        }

        this._packageVersion = version;
        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithFiles(params string[] files)
    {
        if (files?.Length > 0)
        {
            this._baseFiles.AddRange(files);
        }

        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithDeps(params string[] dependencies)
    {
        if (dependencies?.Length > 0)
        {
            this._baseDeps.AddRange(dependencies);
        }

        return this;
    }

    IPaketTemplateBuilder IPaketTemplateBuilder.WithOptions(params string[] options)
    {
        if (options?.Length > 0)
        {
            this._baseOptions.AddRange(options);
        }

        return this;
    }

    public void Create()
    {
        var templateFileContent = this.BuildContent();

        if (this._fileSystem.File.Exists(this._templatePath))
        {
            this._fileSystem.File.Delete(this._templatePath);
        }

        templateFileContent.WriteToDisk(this._fileSystem, this._templatePath, Encoding.UTF8);
        this._fileRegistry.FileCreated(this._templatePath);
        Log.Debug(
            "Created paket template file: type '{type}' : {templatePath}",
            this._templateType,
            this._templatePath
        );
    }

    [SuppressMessage("Globalization", "CA1308", Justification = "Paket template file types (file, project) are lower-case keywords in the template format")]
    private FileContentBuilder BuildContent()
    {
        var optionsToApply = this._baseOptions.Concat(this._metaOptions).ToArray();
        var templateFileContent = FileContentBuilder
            .Empty()
            .AppendLine($"type {this._templateType.ToString().ToLower(CultureInfo.InvariantCulture)}")
            .ConditionalAppendLine(
                () => !string.IsNullOrWhiteSpace(this._packageName),
                $"id {this._packageName}"
            )
            .ConditionalAppendLine(() => this._packageVersion != null && this._templateType == TemplateType.File, $"version {this._packageVersion}")
            .ConditionalAppendLine(
                () => !string.IsNullOrWhiteSpace(this._packageAuthor),
                $"authors {this._packageAuthor}"
            )
            .ConditionalAppendLine(
                () => !string.IsNullOrWhiteSpace(this._packageDescription),
                "description",
                $"  {this._packageDescription}"
            );

        foreach (var option in optionsToApply)
        {
            templateFileContent.AppendLine(option);
        }

        AppendSection(templateFileContent, "files", this._baseFiles.Concat(this._metaFiles));
        AppendSection(templateFileContent, "dependencies", PaketDependencyResolver.Resolve(this._baseDeps.Concat(this._metaDeps), this._repoVersions));

        return templateFileContent;
    }

    // a heading and its entries, indented beneath it - nothing at all when there are no entries
    private static void AppendSection(FileContentBuilder content, string heading, IEnumerable<string> entries)
    {
        var entriesToAppend = entries.ToArray();
        if (entriesToAppend.Length == 0)
        {
            return;
        }

        content.AppendLine(heading);
        foreach (var entry in entriesToAppend)
        {
            content.AppendLine($"  {entry}");
        }
    }
}
