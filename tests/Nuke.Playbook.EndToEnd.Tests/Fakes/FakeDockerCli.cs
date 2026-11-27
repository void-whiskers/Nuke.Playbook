using System;
using System.Collections.Generic;
using System.Linq;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Tests.Fakes;

/// <summary>Records what would have been sent to docker, rather than shelling out.</summary>
internal sealed class FakeDockerCli : IDockerCli
{
    public List<string> Logins { get; } = [];

    /// <summary>The names of images built and loaded into the local docker daemon.</summary>
    public List<string> BuiltAndLoaded { get; } = [];

    /// <summary>The names of images built and pushed in one step.</summary>
    public List<string> BuiltAndPushed { get; } = [];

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

    public void BuildAndPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null)
        where T : DockerImage
    {
        var names = images.SelectMany(i => i.Actions).Select(a => a.Name).ToArray();
        this.BuiltAndPushed.AddRange(names);
        FakeLog.Did("docker", $"build and push {string.Join(", ", names)}");
    }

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
}
