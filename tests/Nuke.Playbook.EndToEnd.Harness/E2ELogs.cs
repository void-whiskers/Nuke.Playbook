using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// Keeps the log of every build the end-to-end tests run, as a file named for the test that ran it. The logs of the tests that pass are the ones nobody reads and everybody
/// scrolls past, so they are not in the output of the test run (a passed test's output is not shown); they are here, and a CI workflow keeps this folder as an artifact.
/// </summary>
internal static class E2ELogs
{
    private static readonly Lazy<string> _directory = new(Prepare);
    private static int _count;

    /// <summary>The folder the logs go to: <c>E2E_LOG_DIR</c> when that is set, else <c>.build_temp/e2e-logs</c> of the repository (emptied when a test run starts).</summary>
    public static string Directory => _directory.Value;

    public static void Write(string log, ITestOutputHelper? output, string buildName)
    {
        var name = Sanitise(TestName(output) ?? buildName);
        System.IO.File.WriteAllText(Path.Combine(Directory, $"{name}.{Interlocked.Increment(ref _count):D4}.log"), log);
    }

    internal static string Sanitise(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat([' ', '(', ')', ',', '"', '\'']).ToHashSet();
        var safe = string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c));
        return safe.Length > 120 ? safe[..120] : safe;
    }

    // xunit does not say which test an output helper belongs to, but the helper knows
    private static string? TestName(ITestOutputHelper? output) =>
        (output?.GetType().GetField("test", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(output) as ITest)?.DisplayName;

    private static string Prepare()
    {
        var configured = Environment.GetEnvironmentVariable("E2E_LOG_DIR");
        if (!string.IsNullOrEmpty(configured))
        {
            // somewhere the person chose: nothing in it is deleted
            System.IO.Directory.CreateDirectory(configured);
            return configured;
        }

        var directory = Path.Combine(RepositoryRoot() ?? Path.GetTempPath(), ".build_temp", "e2e-logs");
        System.IO.Directory.CreateDirectory(directory);
        foreach (var old in System.IO.Directory.EnumerateFiles(directory, "*.log"))
        {
            System.IO.File.Delete(old);
        }

        return directory;
    }

    private static string? RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (System.IO.File.Exists(Path.Combine(directory.FullName, "Nuke.Playbook.sln")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
