namespace Nuke.Playbook.Versioning;

public enum BuildType
{
    /// <summary>
    /// Building a regular branch like feature/ work/ etc. Excluding release candidates and main/master
    /// </summary>
    Branch,

    /// <summary>
    /// Building a Pull Request, excluding any pr's release-* => main/master (not creating a release)
    /// </summary>
    PullRequest,

    /// <summary>
    /// Building a Pull Request, only pr's release-* => main/master (creating a release)
    /// </summary>
    VersioningPullRequest,

    /// <summary>
    /// Building a Release Candidate branch (release-*
    /// </summary>
    ReleaseCandidate,

    /// <summary>
    /// Building the main/master branch after a release has been merged
    /// </summary>
    Release,

    /// <summary>
    /// Workflow triggered against main.master to replace the current release with a major change
    /// </summary>
    MajorBump,

    /// <summary>
    /// Workflow triggered against main/master to cut a hotfix branch off the current released version
    /// </summary>
    HotFixBump,

}
