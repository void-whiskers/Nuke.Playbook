using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Versioning;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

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
    private readonly IDockerScannerSource _scanners;
    private readonly DockerScanSettings _scanSettings;

    public DockerService(
        IBuildContextMutator buildContext, IDockerCli cli, IDockerSettingsProvider settingsProvider, ILocalBaseImageResolver localBaseImageResolver, IFileSystem fileSystem, IImageArchives archives,
        IDockerScannerSource scanners, DockerScanSettings scanSettings)
    {
        this._archives = archives;
        this._scanners = scanners;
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

    public void BuildBaseImages(bool forPush)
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
        this.Load(baseImages, null, forPush);
    }

    public void BuildAppImages(bool forPush)
    {
        var applicationImages = this._buildContext.BuildItems.OnlyChanged().WithAction<ApplicationImage>().ToArray();

        // build application images, if the app has a LocalBase set then use the local build tag
        this.Load(applicationImages, action => this._localBaseImageResolver.Resolve(action.LocalBase), forPush);
    }

    // An image that is going to be pushed is built once, here: what is checked (the bill of materials, the scans) is what is pushed. It is built the way a pushed
    // image is, with a provenance attestation and writing the build cache, which the containerd image store can keep when the image is loaded (and the classic one
    // cannot: there the image is pushed without it, and the build says so).
    private void Load<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool forPush)
        where T : DockerImage
    {
        if (!forPush)
        {
            this._cli.BuildAndLoad(images, resolveLocalBase);
            return;
        }

        var provenance = this._cli.UsesContainerdImageStore();
        if (!provenance)
        {
            Log.Warning("Docker is not using the containerd image store, so the images are pushed without a provenance attestation. Enable it in the daemon's settings (\"features\": {\"containerd-snapshotter\": true})");
        }

        this._cli.BuildAndLoadForPush(images, resolveLocalBase, provenance);
    }

    // the images that were built and loaded are the ones pushed: not built again, so the pushed image is the one that was scanned
    public void PublishImages()
    {
        this._cli.PushLoaded(this._buildContext.BuildItems.OnlyChanged().WithAction<DockerImage>().ToArray());
    }

    // The images of this build, one at a time, so that only one of them is on the disk at once: each is saved, its bill of materials is made (a release candidate makes
    // them for every image, one this build did not change as it is in the registry) and every scanner the build has looks at it (an image this build changed), and then
    // the archive is removed. What the scanners find is reported, and kept: the full report of each is a file for the build's artifacts, and the findings go to the
    // pull request's comment and checks. The build only fails when it was told which severity does that, so a build that adds a scanner is not broken by the
    // vulnerabilities already in its images.
    public void CheckImages(bool makeSboms, bool scan)
    {
        var results = new List<ScanResult>();
        this.RemoveEarlierReports(scan);

        try
        {
            foreach (var item in this._buildContext.BuildItems.WithAction<DockerImage>())
            {
                var changed = item.Version.HasChanged;
                var scanThis = scan && changed && this._scanners.Scanners.Count > 0;
                if (!makeSboms && !scanThis)
                {
                    continue;
                }

                foreach (var action in item.Actions)
                {
                    this.CheckImage(action, item.Version.VersionAtBuildTime, pullFirst: !changed, makeSboms, scanThis, results);
                }
            }
        }
        finally
        {
            // set before a failure is thrown, and when one of the scans is: what was found is still in the build's comment
            var failOn = this._scanSettings.FailOn;
            this._buildContext.SetImageScans(results.Select(r => ToSummary(r, failOn)).ToArray());
        }

        FailForFindings(results, this._scanSettings.FailOn);
    }

    // A release checks every image of the repository at the version it releases: the one it has just promoted, or the release an unchanged image is at. Each is pulled, as
    // promotion only tags it in the registry. Its bill of materials is made when the release has no candidate package to take them from, and every scanner looks
    // at it, so that the release says what is known about all of what it ships on the day it ships. What is found is reported and never fails the release: it
    // is merged by now, and the candidate's scans were the ones that could stop it.
    public void CheckReleaseImages(bool makeSboms, bool scan)
    {
        var results = new List<ScanResult>();
        var scanThem = scan && this._scanners.Scanners.Count > 0;
        this.RemoveEarlierReports(scanThem);

        try
        {
            foreach (var item in this._buildContext.BuildItems.WithAction<DockerImage>())
            {
                foreach (var action in item.Actions)
                {
                    this.CheckImage(action, item.Version.VersionAtBuildTime.ReleaseVersion(), pullFirst: true, makeSboms, scanThem, results);
                }
            }
        }
        finally
        {
            this._buildContext.SetImageScans(results.Select(r => ToSummary(r, failOn: null)).ToArray());
        }
    }

    // reports left by an earlier build on this machine or runner are not this build's artifacts
    private void RemoveEarlierReports(bool scan)
    {
        var reports = ScanFiles.Directory(this._buildContext.TempDir);
        if (scan && this._fileSystem.Directory.Exists(reports))
        {
            this._fileSystem.Directory.Delete(reports, recursive: true);
        }
    }

    private void CheckImage(DockerImage action, Version version, bool pullFirst, bool makeSbom, bool scan, List<ScanResult> results)
    {
        var image = $"{action.FullyQualifiedName}:{version}";
        var archive = this._archives.Get(image, pullFirst);
        try
        {
            if (makeSbom)
            {
                var file = SbomFiles.For(this._buildContext.TempDir, SbomKind.Docker, action.NativeName);
                this._fileSystem.Directory.CreateDirectory(file.Parent);
                Log.Information("Making the software bill of materials of {image}", image);
                this._cli.GenerateSbom(archive, file, action.FullyQualifiedName, version.ToString());
            }

            if (scan)
            {
                foreach (var scanner in this._scanners.Scanners)
                {
                    Log.Information("Scanning {image} with {scanner}", image, scanner.Name);
                    var result = scanner.Scan(new ImageToScan(image, version.ToString(), archive));
                    this.KeepReport(result);
                    ReportScan(result, this._scanSettings.ListedFrom);
                    results.Add(result);
                }
            }
        }
        finally
        {
            this._archives.Release(image);
        }
    }

    // the whole of what a scanner reported, for the build's artifacts: a check and a comment show only as much as fits
    private void KeepReport(ScanResult result)
    {
        var file = ScanFiles.For(this._buildContext.TempDir, result.Scanner, result.Image);
        this._fileSystem.Directory.CreateDirectory(file.Parent);
        this._fileSystem.File.WriteAllText(file, result.Report ?? System.Text.Json.JsonSerializer.Serialize(result.Findings, _reportOptions));
    }

    private static readonly System.Text.Json.JsonSerializerOptions _reportOptions = new() { WriteIndented = true };

    private static ImageScanSummary ToSummary(ScanResult result, Severity? failOn) =>
        new()
        {
            Image = result.Image,
            Scanner = result.Scanner,
            Vulnerabilities = result.Findings.Select(f => new ImageVulnerability(f.Id, f.Severity.ToString(), f.Package, f.PackageVersion, f.FixedIn)).ToArray(),
            FailedBuild = failOn is { } threshold && result.CountFixable(threshold) > 0,
        };

    // The findings that matter are named, so that a build that fails because of them says which: the ones at the severity that fails the build, or High when nothing
    // does (and nothing less serious than that is listed: the report has them).
    private static void ReportScan(ScanResult result, Severity listed)
    {
        if (result.Findings.Count == 0)
        {
            Log.Information("{scanner} found no vulnerabilities in {image}", result.Scanner, result.Image);
            return;
        }

        var counts = string.Join(", ", result.Findings.GroupBy(f => f.Severity).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} {g.Key}"));
        Log.Warning("{scanner} found {total} vulnerabilities in {image}: {counts}", result.Scanner, result.Findings.Count, result.Image, counts);

        foreach (var finding in result.Findings.Where(f => f.Severity >= listed).OrderByDescending(f => f.Severity).ThenBy(f => f.Id, StringComparer.Ordinal).Take(MostFindingsShown))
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

        // only a vulnerability that has a fix fails the build: one nothing can be done about is reported (and says "no fix yet"), and does not stop what can be shipped
        var failed = results.Where(r => r.CountFixable(threshold) > 0).ToArray();
        if (failed.Length == 0)
        {
            return;
        }

        var summary = string.Join("; ", failed.Select(r => $"{r.CountFixable(threshold)} in {r.Image} ({r.Scanner})"));
        throw new BuildConfigurationException(
            $"Image scanning found vulnerabilities of {threshold} severity or worse that have a fix: {summary}. The reports are in the build's artifacts. Fix them, or raise DockerScanFailOn to let the build pass.");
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
