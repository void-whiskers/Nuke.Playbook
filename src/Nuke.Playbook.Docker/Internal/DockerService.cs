using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Versioning;
using Serilog;

namespace Nuke.Playbook.Docker.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DockerService : IDockerService
{
    // how many of the worst findings of an image are listed in the build's output, which is a summary and not the report
    private const int MostFindingsShown = 25;

    private readonly IBuildContextMutator _buildContext;
    private readonly IDockerCli _cli;
    private readonly IFileSystem _fileSystem;
    private readonly ILocalBaseImageResolver _localBaseImageResolver;
    private readonly IDockerSettingsProvider _settingsProvider;
    private readonly IImageArchives _archives;
    private readonly IReadOnlyCollection<IDockerScanner> _scanners;
    private readonly DockerScanSettings _scanSettings;

    public DockerService(
        IBuildContextMutator buildContext, IDockerCli cli, IDockerSettingsProvider settingsProvider, ILocalBaseImageResolver localBaseImageResolver, IFileSystem fileSystem, IImageArchives archives,
        IEnumerable<IDockerScanner> scanners, DockerScanSettings scanSettings)
    {
        this._archives = archives;
        this._scanners = scanners.ToArray();
        this._scanSettings = scanSettings;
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
                var file = SbomFiles.For(this._buildContext.TempDir, SbomKind.Docker, action.NativeName);
                this._fileSystem.Directory.CreateDirectory(file.Parent);

                Log.Information("Making the software bill of materials of {image}", image);
                var archive = this._archives.Get(image, pullFirst: !item.Version.HasChanged);
                this._cli.GenerateSbom(archive, file, action.FullyQualifiedName, version.ToString());
            }
        }
    }

    // The images this build made, before any of them is published: every scanner the build has looks at each one, and what they find is reported. The build
    // only fails when it was told which severity does that, so a build that adds a scanner is not broken by the vulnerabilities already in its images.
    public void ScanImages()
    {
        var results = new List<ScanResult>();
        foreach (var item in this._buildContext.BuildItems.OnlyChanged().WithAction<DockerImage>())
        {
            var version = item.Version.VersionAtBuildTime;
            foreach (var action in item.Actions)
            {
                var image = $"{action.FullyQualifiedName}:{version}";
                var archive = this._archives.Get(image, pullFirst: false);
                foreach (var scanner in this._scanners)
                {
                    Log.Information("Scanning {image} with {scanner}", image, scanner.Name);
                    var result = scanner.Scan(new ImageToScan(image, version.ToString(), archive));
                    ReportScan(result);
                    results.Add(result);
                }
            }
        }

        // set before a failure is thrown: a build that failed because of what was found says what in its comment
        this._buildContext.SetImageScans(results.Select(ToSummary).ToArray());
        FailForFindings(results, this._scanSettings.FailOn);
    }

    private static ImageScanSummary ToSummary(ScanResult result) =>
        new()
        {
            Image = result.Image,
            Scanner = result.Scanner,
            Vulnerabilities = result.Findings.Select(f => new ImageVulnerability(f.Id, f.Severity.ToString(), f.Package, f.PackageVersion, f.FixedIn)).ToArray(),
        };

    private static void ReportScan(ScanResult result)
    {
        if (result.Findings.Count == 0)
        {
            Log.Information("{scanner} found no vulnerabilities in {image}", result.Scanner, result.Image);
            return;
        }

        var counts = string.Join(", ", result.Findings.GroupBy(f => f.Severity).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} {g.Key}"));
        Log.Warning("{scanner} found {total} vulnerabilities in {image}: {counts}", result.Scanner, result.Findings.Count, result.Image, counts);
        foreach (var finding in result.Findings.Where(f => f.Severity >= Severity.High).OrderByDescending(f => f.Severity).ThenBy(f => f.Id, StringComparer.Ordinal).Take(MostFindingsShown))
        {
            var fix = finding.FixedIn is null ? "no fix yet" : $"fixed in {finding.FixedIn}";
            Log.Information("  {severity} {id} in {package} {version} ({fix})", finding.Severity, finding.Id, finding.Package, finding.PackageVersion, fix);
        }
    }

    private static void FailForFindings(IReadOnlyCollection<ScanResult> results, Severity? failOn)
    {
        if (failOn is not { } threshold)
        {
            return;
        }

        var failed = results.Where(r => r.Count(threshold) > 0).ToArray();
        if (failed.Length == 0)
        {
            return;
        }

        var summary = string.Join("; ", failed.Select(r => $"{r.Count(threshold)} in {r.Image} ({r.Scanner})"));
        throw new BuildConfigurationException(
            $"Image scanning found vulnerabilities of {threshold} severity or worse: {summary}. Fix them, or raise DockerScanFailOn to let the build pass.");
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
