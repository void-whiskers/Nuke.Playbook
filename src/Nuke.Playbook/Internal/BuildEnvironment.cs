using Nuke.Common;
using Nuke.Common.CI.AzurePipelines;
using Nuke.Common.CI.GitHubActions;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Internal.Github;

namespace Nuke.Playbook.Internal;

/// <summary>Forwards IBuildEnvironment to the running build - see there.</summary>
internal sealed class BuildEnvironment : IBuildEnvironment
{
    private readonly IBase _build;

    public BuildEnvironment(IBase build, AbsolutePath rootDirectory)
    {
        this._build = build;
        this.RootDirectory = rootDirectory;
    }

    public AbsolutePath RootDirectory { get; }

    public CiHost? Ci => this._build.Host switch
    {
        GitHubActions github => new GitHubCiHost(github.Repository, github.RunId, github.RefName, github.HeadRef, github.BaseRef, PullRequestNumberOf(github), github.Token, github.RunLink()),
        AzurePipelines azure => new AzureCiHost(azure.PullRequestId, azure.PullRequestSourceBranch, azure.PullRequestTargetBranch, azure.BuildId),
        _ => null,
    };

    public GitRepository Repository => this._build.Repository;

    public bool IsServerBuild => this._build.IsServerBuild;

    public bool IsSucceeding => this._build.IsSucceeding;

    public bool IsFailing => this._build.IsFailing;

    public bool KeepFilesOnDisk => this._build.KeepFilesOnDisk;

    public bool IsReleaseMajorScheduled => this._build.ScheduledTargets.Contains(this._build.ReleaseMajor);

    public bool IsReleaseHotFixScheduled => this._build.ScheduledTargets.Contains(this._build.ReleaseHotFix);

    public string RepoToken => this._build.RepoToken;

    public string? FinalMessage
    {
        get => this._build.FinalMessage;
        set => this._build.FinalMessage = value;
    }

    // Nuke reads the number from the event payload and throws for an event that has none, which is every push
    internal static int? PullRequestNumberOf(GitHubActions github) => github.IsPullRequest ? github.PullRequestNumber : null;
}
