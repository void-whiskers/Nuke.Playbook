using Nuke.Common.Git;
using Nuke.Common.IO;

namespace Nuke.Playbook.Context;

/// <summary>
/// Our abstraction over the running Nuke build - the CI host, the repository, the root directory and the
/// handful of build state flags the core services need - so they depend on this instead of on Nuke's
/// build, host and static classes directly. IBase extends INukeBuild and cannot be faked, and Nuke's own
/// GitHubActions/AzurePipelines host classes cannot be built from test code. Custom targets in a build
/// definition can still switch on Nuke's own Host if they prefer. Registered by CoreBoot before any
/// plugin runs, so a plugin (or the end-to-end harness) can replace it. The real implementation reads the
/// running build lazily, so each read sees the state at that moment.
/// </summary>
public interface IBuildEnvironment
{
    /// <summary>The repository root. Replaces reading NukeBuild.RootDirectory.</summary>
    AbsolutePath RootDirectory { get; }

    /// <summary>The CI system running the build, or null when it is not one we know (a local build).</summary>
    CiHost? Ci { get; }

    GitRepository Repository { get; }

    bool IsServerBuild { get; }

    bool IsSucceeding { get; }

    bool IsFailing { get; }

    /// <summary>The [Local only] keepFiles parameter.</summary>
    bool KeepFilesOnDisk { get; }

    /// <summary>Whether the ReleaseMajor target is part of this run.</summary>
    bool IsReleaseMajorScheduled { get; }

    /// <summary>Whether the ReleaseHotFix target is part of this run.</summary>
    bool IsReleaseHotFixScheduled { get; }

    /// <summary>Repository admin token. Throws when it isn't set, so only read it where it is needed.</summary>
    string RepoToken { get; }

    /// <summary>The banner Playbook.OnBuildFinished() prints - see IBase.FinalMessage.</summary>
    string? FinalMessage { get; set; }
}
