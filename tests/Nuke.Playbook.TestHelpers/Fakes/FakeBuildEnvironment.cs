using System;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Settable IBuildEnvironment double. Ci is null (a local build) unless a test sets one, so by default
/// every GitHub/Azure branch is skipped; set it to a GitHubCiHost/AzureCiHost to take them.
/// </summary>
public sealed class FakeBuildEnvironment : IBuildEnvironment
{
    private string? _finalMessage;

    private bool _succeeding = true;

    /// <summary>
    /// The build that is running, when there is one - an end-to-end run points this at the real build, so this reports whether it has had
    /// a failed target and hands it the final message, as the environment of a real build does.
    /// </summary>
    public Func<IBase?>? RunningBuild { get; set; }

    public AbsolutePath RootDirectory { get; set; } = (AbsolutePath)"/tmp/fake-repo";

    public CiHost? Ci { get; set; }

    public GitRepository Repository { get; set; } = RepositoryOn("main", (AbsolutePath)"/tmp/fake-repo");

    public bool IsServerBuild { get; set; }

    public bool IsSucceeding
    {
        get => this._succeeding && (this.RunningBuild?.Invoke()?.IsSucceeding ?? true);
        set => this._succeeding = value;
    }

    public bool IsFailing => !this.IsSucceeding;

    public bool KeepFilesOnDisk { get; set; }

    public bool IsReleaseMajorScheduled { get; set; }

    public bool IsReleaseHotFixScheduled { get; set; }

    public string RepoToken { get; set; } = "repo-token";

    public string? FinalMessage
    {
        get => this._finalMessage;
        set
        {
            this._finalMessage = value;
            if (this.RunningBuild?.Invoke() is { } build)
            {
                build.FinalMessage = value;
            }
        }
    }

    public static GitRepository RepositoryOn(string branch, AbsolutePath directory) => new(
        protocol: null,
        endpoint: "example.com",
        identifier: "test/repo",
        branch: branch,
        localDirectory: directory,
        head: "0000000000000000000000000000000000000000",
        commit: "0000000000000000000000000000000000000000",
        tags: [],
        remoteName: "origin",
        remoteBranch: branch);
}
