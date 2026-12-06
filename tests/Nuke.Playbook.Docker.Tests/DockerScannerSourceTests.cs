using System;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Docker.Scanning;
using SimpleInjector;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// The scanners come from whatever scanner plugins added to the container, in whichever order the plugins registered
public class DockerScannerSourceTests
{
    internal sealed class Scanner : IDockerScanner
    {
        public string Name => "scanner";

        public ScanResult Scan(ImageToScan image) => throw new NotSupportedException();
    }

    private static Container Container() => new() { Options = { AllowOverridingRegistrations = true } };

    [Fact]
    public void Scanners_WhenNoPluginAddedOne_AreNone()
    {
        using var container = Container();

        new DockerScannerSource(container).Scanners.Should().BeEmpty();
    }

    [Fact]
    public void Scanners_AreTheOnesPluginsAdded_WhateverTheOrderTheyRegisteredIn()
    {
        using var container = Container();
        var source = new DockerScannerSource(container);
        container.Collection.AppendInstance<IDockerScanner>(new Scanner());
        container.RegisterInstance<IDockerScannerSource>(source);

        source.Scanners.Should().ContainSingle();
    }
}
