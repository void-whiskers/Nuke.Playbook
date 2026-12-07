using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using SimpleInjector;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// Runs a whole Nuke build in-process through the public <see cref="IBuild"/> API, against a directory,
/// file system, tone and set of fakes the test chooses - what makes an isolated end-to-end run possible
/// without a real subprocess.
/// </summary>
internal static class TestBuildRunner
{
    // Nuke keeps its own build log (and temp directory) under its root, which would be the real repository
    // - and when the tests run inside a nuke build, that log file is locked by the outer build. So Nuke's root
    // is pointed at a throwaway directory instead, for the whole test process: Nuke works its root out once,
    // the first time anything asks, so it is set once, as this assembly is first used (every build the tests run goes through it), not per run.
    private static readonly string _nukeRoot = Directory.CreateTempSubdirectory("nuke-playbook-nuke-root-").FullName;

    /// <param name="rootDirectory">The directory the build runs against, instead of NukeBuild.RootDirectory.</param>
    /// <param name="name">The build's name.</param>
    /// <param name="staticVersioning">Whether the build uses static versioning.</param>
    /// <param name="sbomPackageId">The name the build definition gives the software bill of materials package, when it asks for them.</param>
    /// <param name="overrides">
    /// Runs as one more plugin after every plugin generated onto the build definition, with the container and
    /// plugin context, so it can replace anything they (or CoreBoot) registered - the fake git/GitHub clients,
    /// the plugins' CLI wrappers, and so on.
    /// </param>
    /// <param name="tone">Pins the tone of the PR comments, which is otherwise picked at random per build.</param>
    /// <param name="entry">
    /// Starts the build at this target instead of the default FullBuild.
    /// </param>
    /// <param name="fileSystem">
    /// Replaces the real file system for the whole build. Passed in here rather than registered by
    /// <paramref name="overrides"/> because plugins capture it while registering, before overrides run.
    /// </param>
    public static int Run<T>(AbsolutePath rootDirectory, string name = "e2e-test", bool staticVersioning = false,
        Action<Container, IPluginContext>? overrides = null, IFileSystem? fileSystem = null, PlaybookTarget? entry = null, Tone? tone = null, string? sbomPackageId = null)
        where T : Playbook, new()
    {
        ForgetParametersFromEarlierRuns();
        GiveNukeTheseArguments([]);
        ForgetMessagesFromEarlierRuns();

        try
        {
            return RunCore<T>(rootDirectory, name, staticVersioning, overrides, fileSystem, entry, tone, sbomPackageId);
        }
        finally
        {
            // Nuke holds its log file open for the life of the process; a new file at the same path is not
            // locked by the old handle, so the next run can start its own
            var log = Path.Combine(_nukeRoot, ".nuke", "temp", "build.log");
            if (System.IO.File.Exists(log))
            {
                System.IO.File.Delete(log);
            }
        }
    }

    // Nuke remembers the value of every [Parameter] it has read for the life of the process, so the second run in a process would
    // see the first run's DockerRegistry, DockerOrg and so on whatever its own environment says. Clearing that cache is the only
    // way to give each run its own parameters; it lives in a Nuke internal, so a Nuke upgrade that moves it fails here, loudly.
    private static void ForgetParametersFromEarlierRuns()
    {
        var cache = typeof(NukeBuild).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            .Where(field => string.Equals(field.Name, "s_valueCache", StringComparison.Ordinal))
            .Select(field => field.GetValue(null))
            .SingleOrDefault()
            ?? throw new InvalidOperationException("Nuke's parameter value cache (s_valueCache) was not found - Nuke has changed, and the harness can no longer give each run its own parameters.");

        cache.GetType().GetMethod("Clear")!.Invoke(cache, null);
    }

    // The summary Nuke prints when a build ends lists every error and warning logged so far, from a sink that lives as long as the process: so a run
    // would report the errors of every run before it. Emptying the sink gives each run a summary of its own.
    private static void ForgetMessagesFromEarlierRuns()
    {
        var sink = typeof(NukeBuild).Assembly.GetType("Nuke.Common.Execution.Logging+InMemorySink")
            ?? throw new InvalidOperationException("Nuke's in-memory log sink was not found - Nuke has changed, and the harness can no longer give each run its own summary.");
        var instance = sink.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null);
        var events = (IList)sink.GetField("_logEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

        events.Clear();
    }

    // Nuke reads the command line of the process it runs in for the targets to run and for parameters. A test host's command line is not a build's: Rider's
    // runner starts the tests with a "connect" argument, which Nuke then looks for as a target. So each run is given the arguments it means to have (none).
    internal static void GiveNukeTheseArguments(string[] arguments)
    {
        var nuke = typeof(NukeBuild).Assembly;
        var service = nuke.GetType("Nuke.Common.ParameterService")
            ?? throw new InvalidOperationException("Nuke's ParameterService was not found - Nuke has changed, and the harness can no longer give each run its own arguments.");
        var provider = service.GetField("_argumentParserProvider", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Nuke's argument parser provider was not found - Nuke has changed, and the harness can no longer give each run its own arguments.");
        var parser = provider.FieldType.GetGenericArguments()[0].GetConstructor([typeof(IEnumerable<string>)])!;
        var instance = service.GetField("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null);

        provider.SetValue(instance, Expression.Lambda(provider.FieldType, Expression.New(parser, Expression.Constant(arguments, typeof(IEnumerable<string>)))).Compile());
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "Only the end-to-end test libraries load this library, and every build they run starts in it, so its module initializer runs before Nuke works out its root")]
    internal static void PointNukeAtAThrowawayRoot()
    {
        Directory.CreateDirectory(Path.Combine(_nukeRoot, ".nuke"));
        Environment.SetEnvironmentVariable("NUKE_ROOT", _nukeRoot);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(_nukeRoot, recursive: true);
    }

    private static int RunCore<T>(AbsolutePath rootDirectory, string name, bool staticVersioning,
        Action<Container, IPluginContext>? overrides, IFileSystem? fileSystem, PlaybookTarget? entry, Tone? tone, string? sbomPackageId)
        where T : Playbook, new()
    {
        var build = Internal.Build.For(name)
            .WithRootDirectory(rootDirectory);

        if (sbomPackageId != null)
        {
            build.WithSbom(sbomPackageId);
        }

        if (staticVersioning)
        {
            build.WithStaticVersioning();
        }

        if (fileSystem != null)
        {
            build.WithFileSystem(fileSystem);
        }

        if (tone != null)
        {
            build.WithTone(tone.Value);
        }

        if (overrides != null)
        {
            ((Internal.Build)build).WithAdditionalPlugin(typeof(TestBuildRunner), overrides);
        }

        return build.Run<T>(entry ?? PlaybookTarget.FullBuild);
    }
}
