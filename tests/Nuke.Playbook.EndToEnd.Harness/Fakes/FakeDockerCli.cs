using System;
using System.Collections.Generic;
using System.Linq;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Harness.Fakes;

/// <summary>Records what would have been sent to docker, rather than shelling out.</summary>
internal sealed class FakeDockerCli : IDockerCli
{
    public List<string> Logins { get; } = [];

    /// <summary>The names of images built and loaded into the local docker daemon.</summary>
    public List<string> BuiltAndLoaded { get; } = [];

    /// <summary>The images built to be pushed (a subset of <see cref="BuiltAndLoaded"/>), and whether they carry a provenance attestation.</summary>
    public List<(string Name, bool Provenance)> BuiltForPush { get; } = [];

    /// <summary>The names of images that were built and loaded and then pushed: what is pushed is what was built.</summary>
    public List<string> PushedLoaded { get; } = [];

    /// <summary>Whether the daemon keeps its images in the containerd image store.</summary>
    public bool Containerd { get; set; } = true;

    /// <summary>The candidates that were given release tags in the registry, with those tags.</summary>
    public List<(string Source, IReadOnlyCollection<string> Targets)> Retagged { get; } = [];

    public List<string> Pulled { get; } = [];
    public List<(string Source, string Target)> Tagged { get; } = [];
    public List<string> Pushed { get; } = [];

    public void Login(string username, string token, string registryName)
    {
        this.Logins.Add($"{username}@{registryName}");
        FakeLog.Did("docker", $"login {username}@{registryName}");
    }

    public void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null)
        where T : DockerImage
    {
        var names = images.SelectMany(i => i.Actions).Select(a => a.Name).ToArray();
        this.BuiltAndLoaded.AddRange(names);
        FakeLog.Did("docker", $"build and load {string.Join(", ", names)}");
    }

    public void BuildAndLoadForPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool provenance)
        where T : DockerImage
    {
        var names = images.SelectMany(i => i.Actions).Select(a => a.Name).ToArray();
        this.BuiltAndLoaded.AddRange(names);
        this.BuiltForPush.AddRange(names.Select(n => (n, provenance)));
        FakeLog.Did("docker", $"build and load {string.Join(", ", names)} to push");
    }

    public void PushLoaded<T>(IReadOnlyCollection<VersionedBuildItem<T>> images)
        where T : DockerImage
    {
        var names = images.SelectMany(i => i.Actions).Select(a => a.Name).ToArray();
        this.PushedLoaded.AddRange(names);
        FakeLog.Did("docker", $"push {string.Join(", ", names)}");
    }

    public bool UsesContainerdImageStore() => this.Containerd;

    public void Retag(string sourceImage, IReadOnlyCollection<string> targetImages)
    {
        this.Retagged.Add((sourceImage, targetImages));
        FakeLog.Did("docker", $"retag {sourceImage} as {string.Join(", ", targetImages)}");
    }

    public void Pull(string image)
    {
        this.Pulled.Add(image);
        FakeLog.Did("docker", $"pull {image}");
    }

    public void Tag(string sourceImage, string targetImage)
    {
        this.Tagged.Add((sourceImage, targetImage));
        FakeLog.Did("docker", $"tag {sourceImage} as {targetImage}");
    }

    public void Push(string image)
    {
        this.Pushed.Add(image);
        FakeLog.Did("docker", $"push {image}");
    }

    /// <summary>The images saved to a file for a scan.</summary>
    public List<string> Saved { get; } = [];

    /// <summary>The software bills of materials made: the image it is for, its name and version in the document, and the file.</summary>
    public List<(string Name, string Version, Nuke.Common.IO.AbsolutePath File)> Sboms { get; } = [];

    public void Save(string image, Nuke.Common.IO.AbsolutePath archive)
    {
        this.Saved.Add(image);
        System.IO.File.WriteAllText(archive, "archive of " + image);
        FakeLog.Did("docker", $"save {image}");
    }

    public void GenerateSbom(Nuke.Common.IO.AbsolutePath archive, Nuke.Common.IO.AbsolutePath outputFile, string name, string version)
    {
        this.Sboms.Add((name, version, outputFile));
        System.IO.File.WriteAllText(outputFile, System.Text.Json.JsonSerializer.Serialize(new { bomFormat = "CycloneDX", metadata = new { component = new { type = "container", name, version } } }));
        FakeLog.Did("docker", $"sbom {name} {version}");
    }
}
