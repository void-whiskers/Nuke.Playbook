using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Text.RegularExpressions;
using Nuke.Common.IO;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Context;
using Nuke.Playbook.File;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using SimpleInjector;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// Everything an end-to-end run needs, owned in one place: an isolated temp directory used as the
/// build's root (Nuke itself keeps a build log under its root, so a real directory is needed even when the
/// build's files are in memory), the file system the build sees, and fakes for git, GitHub and the build
/// environment. Files are added with <see cref="WithFile"/> or loaded from an embedded fixture with
/// <see cref="Fixture"/>; <see cref="OnDisk"/> writes them to the temp directory, <see cref="InMemory"/>
/// keeps them in a <see cref="MockFileSystem"/> so the real disk is never touched by the build's own files.
/// </summary>
internal sealed partial class E2EFixture : IDisposable
{
    private readonly Dictionary<string, string?> _nukeParameters = [];
    private string[] _expectedFailures = [];
    private string[] _expectedSteps = [];
    private string[] _expectedWork = [];

    private E2EFixture(IFileSystem fileSystem, WarGameType type)
    {
        this.Type = type;
        this.Root = (AbsolutePath)Directory.CreateTempSubdirectory("nuke-playbook-e2e-").FullName;
        this.FileSystem = fileSystem;
        this.FileSystem.Directory.CreateDirectory(this.Root);

        this.Environment = new FakeBuildEnvironment
        {
            RootDirectory = this.Root,
            // as in a real build, a target that failed earlier makes the workflow's closing steps see a failing build,
            // and the final message they work out reaches the build, which prints it when it finishes
            RunningBuild = () => Wargame.Current,
            // a plain work branch: main would expect a vnext tag, which only exists after a versioning PR
            Repository = FakeBuildEnvironment.RepositoryOn("work/e2e", this.Root),
        };

        // a build server's run is given where to publish images and how to log in: the workflows set these. A developer's machine is not given them.
        if (type == WarGameType.Server)
        {
            this.WithParameter("DockerRegistry", "ghcr.io/e2e").WithParameter("DockerOrg", "e2e").WithParameter("DockerUsername", "e2e").WithParameter("DockerToken", "e2e-token");
        }
    }

    /// <summary>Whether the builds run as a build server's or as a developer's machine's - see <see cref="WarGameType"/>.</summary>
    public WarGameType Type { get; }

    /// <summary>The name the build definition gives the software bill of materials package (IBuild.WithSbom), or null when it does not ask for them.</summary>
    public string? SbomPackageId { get; set; }

    /// <summary>The isolated directory the build runs against.</summary>
    public AbsolutePath Root { get; }

    /// <summary>The file system the build sees - the real one, or a <see cref="MockFileSystem"/>.</summary>
    public IFileSystem FileSystem { get; }

    public FakeGitClient Git { get; } = new();

    public FakeGithubClient Github { get; } = new();

    /// <summary>Where the build writes its progress while it runs - see <see cref="Wargame"/>. A test passes its own.</summary>
    public ITestOutputHelper? Output { get; set; }

    /// <summary>The tone of the PR comments. Pinned, so a run never depends on the random draw a real build makes.</summary>
    public Tone Tone { get; set; } = Tone.Regular;

    /// <summary>Set <see cref="FakeBuildEnvironment.Ci"/> to take the GitHub or Azure paths.</summary>
    public FakeBuildEnvironment Environment { get; }

    public void Dispose()
    {
        Directory.Delete(this.Root, recursive: true);
    }

    /// <summary>
    /// Says which targets the next run must have run to success. A passing build proves little on its own: targets that only run in some builds are
    /// skipped, and the build still passes. The expectation is checked once the run is over, and then forgotten.
    /// </summary>
    public E2EFixture Expecting(params string[] targets)
    {
        this._expectedSteps = targets;
        return this;
    }

    /// <summary>
    /// Says which targets the next run must have failed in: a build that is meant to fail proves little if it fails somewhere else, or for another
    /// reason. Checked once the run is over, and then forgotten.
    /// </summary>
    public E2EFixture ExpectingFailure(params string[] targets)
    {
        this._expectedFailures = targets;
        return this;
    }

    /// <summary>
    /// Says which work the fakes must have reported in the next run, each as <c>"tool: text"</c> (for example <c>"nuget push: Lib.1.1.0"</c>): the line
    /// <c>[fake tool] ...text...</c> must be in the build log. Checked once the run is over, and then forgotten.
    /// </summary>
    public E2EFixture ExpectingWork(params string[] work)
    {
        this._expectedWork = work;
        return this;
    }

    /// <summary>
    /// Sets a Nuke parameter (<c>DockerRegistry</c>, <c>DockerOrg</c>, ...) for the build's runs, through the
    /// <c>NUKE_*</c> environment variable Nuke reads it from. Restored after each run.
    /// </summary>
    public E2EFixture WithParameter(string name, string value)
    {
        this._nukeParameters[$"NUKE_{name.ToUpperInvariant()}"] = value;
        return this;
    }

    /// <summary>Takes a parameter away, whether the harness gave it or not, so the build is run without it.</summary>
    public E2EFixture WithoutParameter(string name)
    {
        this._nukeParameters[$"NUKE_{name.ToUpperInvariant()}"] = null;
        return this;
    }

    public static E2EFixture OnDisk(WarGameType type = WarGameType.Server) => new(new FileSystem(), type);

    public static E2EFixture InMemory(WarGameType type = WarGameType.Server) => new(new MockFileSystem(), type);

    /// <summary>Adds a file, creating its directories. The path is relative to <see cref="Root"/>.</summary>
    public E2EFixture WithFile(string relativePath, string content)
    {
        this.FileSystem.SafeWriteAllText(this.Root / relativePath, content);
        return this;
    }

    /// <summary>Adds every file of an embedded fixture - see <see cref="EmbeddedFixture"/>.</summary>
    public E2EFixture Fixture(string name)
    {
        foreach (var (path, content) in EmbeddedFixture.Files(name))
        {
            this.WithFile(path, content);
        }

        return this;
    }

    /// <summary>Changes a file that is already there, e.g. to vary one setting of a fixture.</summary>
    public E2EFixture Edit(string path, Func<string, string> change) =>
        this.WithFile(path, change(this.FileSystem.File.ReadAllText(this.Root / path)));

    /// <summary>Takes a file away.</summary>
    public E2EFixture Without(string path)
    {
        this.FileSystem.File.Delete(this.Root / path);
        return this;
    }

    /// <summary>
    /// Runs the build, with the fakes registered by the harness's additional plugin. <paramref name="configure"/>
    /// runs after them, so it can replace any of them or add the plugin fakes (CLI wrappers and so on).
    /// <paramref name="entry"/> starts the build at a target other than FullBuild.
    /// </summary>
    public E2EResult Run<T>(Action<Container, IPluginContext>? configure = null, PlaybookTarget? entry = null)
        where T : Playbook, new()
    {
        // the nested build logs to the console; keep it so a failing test can say why the build stopped
        var originalOut = Console.Out;

        using var captured = new StringWriter();
        Console.SetOut(captured);

        // Nuke fills a parameter from its NUKE_ variable, so the ambient ones (a CI job's token, registry and url) would
        // fill in what a test deliberately leaves out: only the test's own parameters may be set for the run
        var originalParameters = System.Environment.GetEnvironmentVariables().Keys.Cast<string>()
            // NUKE_ROOT is the harness's own, set once for every nested build
            .Where(k => k.StartsWith("NUKE_", StringComparison.Ordinal) && !string.Equals(k, "NUKE_ROOT", StringComparison.Ordinal))
            .Concat(this._nukeParameters.Keys)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(k => k, k => System.Environment.GetEnvironmentVariable(k), StringComparer.Ordinal);
        foreach (var variable in originalParameters.Keys)
        {
            System.Environment.SetEnvironmentVariable(variable, this._nukeParameters.GetValueOrDefault(variable));
        }

        try
        {
            var exitCode = TestBuildRunner.Run<T>(this.Root, fileSystem: this.FileSystem, entry: entry, tone: this.Tone, sbomPackageId: this.SbomPackageId, overrides: (container, context) =>
            {
                container.RegisterInstance<IGitClient>(this.Git);
                container.RegisterInstance<IGithubClient>(this.Github);
                container.RegisterInstance<IBuildEnvironment>(this.Environment);
                configure?.Invoke(container, context);
            });

            var log = AnsiColours().Replace(captured.ToString(), string.Empty);

            // opt-in, for reading a run that passed: E2E_LOG_DIR=/some/dir dotnet test
            var logDirectory = System.Environment.GetEnvironmentVariable("E2E_LOG_DIR");
            if (!string.IsNullOrEmpty(logDirectory))
            {
                Directory.CreateDirectory(logDirectory);
                System.IO.File.WriteAllText(Path.Combine(logDirectory, $"{DateTime.UtcNow:HHmmss.fff}-{typeof(T).Name}.log"), log);
            }

            var result = new E2EResult(exitCode, log);
            this.VerifyExpectations(result);
            return result;
        }
        finally
        {
            Console.SetOut(originalOut);
            foreach (var (variable, value) in originalParameters)
            {
                System.Environment.SetEnvironmentVariable(variable, value);
            }
        }
    }

    private void VerifyExpectations(E2EResult result)
    {
        var steps = this._expectedSteps;
        var work = this._expectedWork;
        var failures = this._expectedFailures;
        this._expectedSteps = [];
        this._expectedWork = [];
        this._expectedFailures = [];

        var missingSteps = steps.Where(step => !string.Equals(result.StatusOf(step), "Succeeded", StringComparison.Ordinal)).ToArray();
        var missingWork = work.Where(expected => !HasWork(result, expected)).ToArray();
        var missingFailures = failures.Where(step => !string.Equals(result.StatusOf(step), "Failed", StringComparison.Ordinal)).ToArray();
        if (missingSteps.Length == 0 && missingWork.Length == 0 && missingFailures.Length == 0)
        {
            return;
        }

        var problems = missingSteps.Select(step => $"  target {step}: expected Succeeded, was {result.StatusOf(step)}")
            .Concat(missingFailures.Select(step => $"  target {step}: expected Failed, was {result.StatusOf(step)}"))
            .Concat(missingWork.Select(expected => $"  no fake reported \"{expected}\""));
        throw new XunitException($"The run did not do what the test expected of it:{System.Environment.NewLine}{string.Join(System.Environment.NewLine, problems)}{System.Environment.NewLine}Targets: {string.Join(", ", result.Targets.Select(t => $"{t.Key}={t.Value}"))}{System.Environment.NewLine}{result.Log}");
    }

    private static bool HasWork(E2EResult result, string expected)
    {
        var separator = expected.IndexOf(": ", StringComparison.Ordinal);
        var tool = separator < 0 ? expected : expected[..separator];
        var text = separator < 0 ? string.Empty : expected[(separator + 2)..];
        return result.FakeWork.Any(line => line.Contains($"[fake {tool}]", StringComparison.Ordinal) && line.Contains(text, StringComparison.Ordinal));
    }

    // Nuke colours its console output, which splits the text a test wants to match on
    [GeneratedRegex("\\x1b\\[[0-9;]*m", RegexOptions.None, 1000)]
    private static partial Regex AnsiColours();
}
