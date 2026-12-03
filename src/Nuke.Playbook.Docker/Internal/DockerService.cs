using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Versioning;
using Serilog;

namespace Nuke.Playbook.Docker.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DockerService : IDockerService
{
    private readonly IBuildContext _buildContext;
    private readonly IDockerCli _cli;
    private readonly IFileSystem _fileSystem;
    private readonly ILocalBaseImageResolver _localBaseImageResolver;
    private readonly IDockerSettingsProvider _settingsProvider;

    public DockerService(IBuildContext buildContext, IDockerCli cli, IDockerSettingsProvider settingsProvider, ILocalBaseImageResolver localBaseImageResolver, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._cli = cli;
        this._settingsProvider = settingsProvider;
        this._localBaseImageResolver = localBaseImageResolver;
        this._fileSystem = fileSystem;
    }

    public void Login(string username, string token)
    {
        this._cli.Login(username, token, this._settingsProvider.Settings.RegistryName);
    }

    public void BuildBaseImages()
    {
        var allBaseImages = this._buildContext.BuildItems.WithAction<BaseImage>().ToArray();

        var baseImages = this._buildContext.BuildItems.OnlyChanged().WithAction<BaseImage>().ToList();

        var applicationImages = this._buildContext.BuildItems.OnlyChanged().WithAction<ApplicationImage>().ToArray();

        var missingLocalBaseImages = new List<string>();
        foreach (var applicationImage in applicationImages)
        {
            foreach (var action in applicationImage.Actions)
            {
                if (!string.IsNullOrWhiteSpace(action.LocalBase))
                {
                    // app has a local base specified, find and add base to
                    var additionalImage = allBaseImages.FirstOrDefault(b => b.Actions.Any(a => string.Equals(a.NativeName, action.LocalBase, StringComparison.OrdinalIgnoreCase)));

                    if (additionalImage != null)
                    {
                        if (!baseImages.Exists(i => string.Equals(i.Name, additionalImage.Name, StringComparison.Ordinal)))
                        {
                            Log.Information("Application image {appImage} depends on {localBaseImage} adding to list of base images to build", applicationImage.Name, additionalImage.Name);
                            baseImages.Add(additionalImage);
                        }
                        else
                        {
                            Log.Information("Application image {appImage} depends on {localBaseImage} which is already due to be built", applicationImage.Name, additionalImage.Name);
                        }
                    }
                    else
                    {
                        missingLocalBaseImages.Add(action.LocalBase);
                        Log.Warning("Application image {appImage} depends on {localBaseImage} but it cannot be found", applicationImage.Name, action.LocalBase);
                    }
                }
            }
        }

        if (missingLocalBaseImages.Count != 0)
        {
            throw new BuildConfigurationException($"Application images listed base images that could not be found: {string.Join(", ", missingLocalBaseImages)}");
        }

        // build base images, add local build only tag
        this._cli.BuildAndLoad(baseImages);
    }

    public void BuildAppImages()
    {
        var applicationImages = this._buildContext.BuildItems.OnlyChanged().WithAction<ApplicationImage>().ToArray();

        // build application images, if the app has a LocalBase set then use the local build tag
        this._cli.BuildAndLoad(applicationImages, action => this._localBaseImageResolver.Resolve(action.LocalBase));
    }

    public void PublishImages()
    {
        var allImages = this._buildContext.BuildItems.OnlyChanged().WithAction<DockerImage>().ToArray();

        // an application image is rebuilt to push, so it builds from the same local base it was built against
        this._cli.BuildAndPush(allImages, action => this._localBaseImageResolver.Resolve((action as ApplicationImage)?.LocalBase));
    }

    // A release candidate's images: one this build changed was built and loaded here, one it did not is in the registry at the version it was released at.
    public void GenerateSboms()
    {
        foreach (var item in this._buildContext.BuildItems.WithAction<DockerImage>())
        {
            var version = item.Version.VersionAtBuildTime;
            foreach (var action in item.Actions)
            {
                var image = $"{action.FullyQualifiedName}:{version}";
                if (!item.Version.HasChanged)
                {
                    this._cli.Pull(image);
                }

                this.ScanImage(action, image, version.ToString());
            }
        }
    }

    // the image is saved to a file next to the bill of materials, which is made from it, and the file is removed again: the scanner never talks to docker
    private void ScanImage(DockerImage action, string image, string version)
    {
        var file = SbomFiles.For(this._buildContext.TempDir, SbomKind.Docker, action.NativeName);
        this._fileSystem.Directory.CreateDirectory(file.Parent);
        var archive = file.Parent / $"{file.NameWithoutExtension}.tar";
        try
        {
            Log.Information("Making the software bill of materials of {image}", image);
            this._cli.Save(image, archive);
            this._cli.GenerateSbom(archive, file, action.FullyQualifiedName, version);
        }
        finally
        {
            if (this._fileSystem.File.Exists(archive))
            {
                this._fileSystem.File.Delete(archive);
            }
        }
    }

    public void Promote()
    {
        // no rebuild needed - the registry already has the image at its rc tag, so promoting it
        // is just giving it its release tags, all at the registry/manifest level (unlike a
        // nupkg, there's no embedded version metadata to rewrite)
        foreach (var image in this._buildContext.AllVersionedDockerImages())
        {
            var rcVersion = image.Version.VersionAtBuildTime;
            var releaseVersion = rcVersion.ReleaseVersion();

            var promotion = new VersionSet
            {
                Original = rcVersion,
                Updated = releaseVersion,
            };

            foreach (var action in image.Actions)
            {
                // gather docker info from build
                var builder = new DockerFileBuilder(action, this._settingsProvider);
                action.Configuring(action, builder, promotion);
                var rcImage = $"{action.FullyQualifiedName}:{rcVersion}";
                var tags = builder.GetPromotionTags();

                Log.Information("Promoting {image} {rcVersion} -> {releaseVersion}", action.FullyQualifiedName, rcVersion, releaseVersion);
                Log.Information("Tags: {tags}", string.Join(", ", tags));

                this._cli.Retag(rcImage, tags);
            }
        }
    }
}
