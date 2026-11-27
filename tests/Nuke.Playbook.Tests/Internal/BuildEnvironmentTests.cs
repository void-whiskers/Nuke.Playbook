using System.Reflection;
using AwesomeAssertions;
using Nuke.Common;
using Nuke.Common.CI.GitHubActions;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Tests.Internal;

// What the build makes of the CI it is running under. Nuke's GitHubActions host reads the GITHUB_* variables and the event payload GitHub writes to
// GITHUB_EVENT_PATH, so each test sets them as a runner would for that event.
[Collection(IBaseStaticState.Name)]
public sealed class BuildEnvironmentTests : IDisposable
{
    private static readonly string[] _variables =
    [
        "GITHUB_ACTIONS", "GITHUB_EVENT_NAME", "GITHUB_EVENT_PATH", "GITHUB_REPOSITORY", "GITHUB_RUN_ID", "GITHUB_REF_NAME", "GITHUB_REF",
        "GITHUB_HEAD_REF", "GITHUB_BASE_REF", "GITHUB_TOKEN", "GITHUB_SERVER_URL", "GITHUB_CONTEXT",
    ];

    private readonly Dictionary<string, string?> _original = _variables.ToDictionary(v => v, Environment.GetEnvironmentVariable, StringComparer.Ordinal);
    private readonly List<string> _eventFiles = [];

    // making a host registers it as Nuke's one (Host.Instance), and the rest of the test run would then read the CI environment through it (the git tests' branch
    // becomes GITHUB_REF on a runner). The host is put back as it was.
    private static readonly FieldInfo _nukeHost = typeof(Host).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _hostBefore = _nukeHost.GetValue(null);

    public void Dispose()
    {
        _nukeHost.SetValue(null, this._hostBefore);

        foreach (var (name, value) in this._original)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        foreach (var file in this._eventFiles)
        {
            System.IO.File.Delete(file);
        }
    }

    // a runner's variables for an event: a push has no head or base ref (the variables are there, empty) and no pull request in its payload
    private GitHubActions Runner(string eventName, string eventJson, string refName, string headRef = "", string baseRef = "")
    {
        var eventFile = Path.GetTempFileName();
        this._eventFiles.Add(eventFile);
        System.IO.File.WriteAllText(eventFile, eventJson);
        Environment.SetEnvironmentVariable("GITHUB_ACTIONS", "true");
        Environment.SetEnvironmentVariable("GITHUB_EVENT_NAME", eventName);
        Environment.SetEnvironmentVariable("GITHUB_EVENT_PATH", eventFile);
        Environment.SetEnvironmentVariable("GITHUB_REPOSITORY", "acme/lib");
        Environment.SetEnvironmentVariable("GITHUB_RUN_ID", "123");
        Environment.SetEnvironmentVariable("GITHUB_REF_NAME", refName);
        Environment.SetEnvironmentVariable("GITHUB_HEAD_REF", headRef);
        Environment.SetEnvironmentVariable("GITHUB_BASE_REF", baseRef);
        Environment.SetEnvironmentVariable("GITHUB_TOKEN", "token");
        Environment.SetEnvironmentVariable("GITHUB_SERVER_URL", "https://github.com");
        Environment.SetEnvironmentVariable("GITHUB_CONTEXT", null);
        return (GitHubActions)Activator.CreateInstance(typeof(GitHubActions), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, null, null)!;
    }

    [Fact]
    public void APushToABranch_HasNoPullRequestNumber()
    {
        var host = this.Runner("push", """{"ref":"refs/heads/release-1.0.0","before":"a","after":"b"}""", "release-1.0.0");

        var number = () => BuildEnvironment.PullRequestNumberOf(host);

        number.Should().NotThrow("a push event has no 'number' in its payload, and Nuke throws if it is asked").Which.Should().BeNull();
    }

    [Fact]
    public void APullRequest_HasItsNumber()
    {
        var host = this.Runner("pull_request", """{"number":7,"action":"synchronize"}""", "7/merge", headRef: "feat/x", baseRef: "release-1.0.0");

        BuildEnvironment.PullRequestNumberOf(host).Should().Be(7);
    }
}
