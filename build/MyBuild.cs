using Nuke.Common.CI.GitHubActions;
using Nuke.Playbook;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Grype;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.DotNet.EntityFramework;
using Nuke.Playbook.Internal;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Paket;
using Nuke.Playbook.Postgres;
using Nuke.Playbook.SqlServer;

namespace _build;

// covers every non-release build: feat/ and develop pushes, PRs into a release-x.x.x branch, and the
// release-x.x.x => main PR that finalises a release's version and tags "vnext" ready for the merge build.
// contents:write is only actually needed by the release-x.x.x => main case (pushing/deleting the vnext
// tag), but permissions apply workflow-wide, so every trigger here gets it.
[GitHubActions("build", GitHubActionsImage.UbuntuLatest, AutoGenerate = false, EnableGitHubToken = true, FetchDepth = 1000,
    OnPullRequestBranches = ["release-*", "main", "master", "develop"],
    OnPushBranches = ["feat/**", "develop"],
    ImportSecrets = ["NUKE_DOCKERTOKEN", "NUKE_NUGETTOKEN", "NUKE_OCTOPUSTOKEN"],
    WritePermissions = [GitHubActionsPermissions.Contents, GitHubActionsPermissions.Packages, GitHubActionsPermissions.PullRequests],
    ReadPermissions = [GitHubActionsPermissions.Actions]
)]
// the tag build - runs once a release-x.x.x => main PR is merged: tags the release, creates the GitHub
// Release, cuts the next release branch and hands default-branch status over to it
[GitHubActions("main", GitHubActionsImage.UbuntuLatest, AutoGenerate = false, EnableGitHubToken = true, FetchDepth = 1000,
    OnPushBranches = ["main", "master"],
    ImportSecrets = ["NUKE_DOCKERTOKEN", "NUKE_NUGETTOKEN", "NUKE_OCTOPUSTOKEN"],
    WritePermissions = [GitHubActionsPermissions.Contents, GitHubActionsPermissions.Packages]
)]
// manually triggered major release cut - bumps every component to the next major version and hands the
// new release-X.0.0 branch default-branch status. Only dispatchable from main/master; ReleaseMajor
// itself asserts this too, and the job also guards against a stray dispatch from the wrong branch.
[GitHubActions("major-release", GitHubActionsImage.UbuntuLatest, AutoGenerate = false, EnableGitHubToken = true, FetchDepth = 1000,
    On = [GitHubActionsTrigger.WorkflowDispatch],
    WritePermissions = [GitHubActionsPermissions.Contents]
)]
// manually triggered hotfix branch cut - creates release-x.x.x from main's HEAD for the current
// released version bumped by a patch. Deliberately pushed via the default GITHUB_TOKEN (not the PAT)
// so the branch creation itself doesn't trigger a build - CI only kicks in once real fix commits land.
[GitHubActions("hotfix", GitHubActionsImage.UbuntuLatest, AutoGenerate = false, EnableGitHubToken = true, FetchDepth = 1000,
    On = [GitHubActionsTrigger.WorkflowDispatch],
    WritePermissions = [GitHubActionsPermissions.Contents]
)]
partial class MyBuild : Playbook, IDotNet, IDocker, IGrypeScanning, IPaket, ISqlServer, IPostgres, IEntityFramework, IOctopusDeployment
{
    public static int Main() => Build
        .For("Nuke - Playbook")
        .WithArt<MyArt>()
        .WithSbom("Nuke.Playbook.sbom")
        .Run<MyBuild>();
}
