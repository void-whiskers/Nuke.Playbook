using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.Context;

/// <summary>
/// The handful of values known immediately at boot, straight from BuildInitOptions - built once by
/// IBase.Initialise (Internal/PluginContext.cs) and reachable via IBase.PluginContext, before the DI
/// container even exists. Safe to hand to each IPlaybookPlugin's Register, since
/// those run inside CoreBoot, before the container is verified and must never call Resolve&lt;T&gt;()/GetInstance&lt;T&gt;()
/// (that locks the container out from under every plugin that hasn't registered yet).
///
/// Deliberately NOT a base interface of IBuildContext (or vice versa), and deliberately NOT the
/// same object as IBuildContext - IBuildContext isn't constructed until IBase.CoreBoot runs (it
/// needs git/PR info this doesn't have) and is only ever reachable through DI from that point on,
/// never via a static accessor. InternalBuildContext takes an IPluginContext in its constructor and
/// forwards these same four properties to it, so both views agree - but this interface's instance
/// and IBuildContext's instance are two different objects, not two access paths to one.
///
/// Deliberately kept to plain, no-external-call values (TempDir, Title, StaticVersioning, Tone) -
/// GitRepository/BaseBranch (both shell out to git) and ParsedMetaFiles/FailedMetaFiles/Gallery
/// aren't included since they aren't known this early; add them here only if a plugin registration
/// genuinely needs one, rather than up front.
/// </summary>
public interface IPluginContext
{
    /// <summary>Same value passed to BuildInitOptions.RootDirectory - the composition root's only source of it.</summary>
    AbsolutePath RootDirectory { get; }

    AbsolutePath TempDir { get; }
    string Title { get; }
    bool StaticVersioning { get; }

    /// <summary>The name of the package the software bills of materials are collected into, when the build definition asked for them (IBuild.WithSbom), otherwise null.</summary>
    string? SbomPackageId { get; }

    /// <summary>Whether the build definition asked for software bills of materials.</summary>
    bool IncludeSbom { get; }
    Tone Tone { get; }

    /// <summary>
    /// The one IFileSystem instance for the build - same instance registered into the container by
    /// Initialise. Exists here too because the couple of plugin Register methods/CoreBoot-time code that
    /// construct objects manually (rather than resolving) need it before the container is safe to
    /// resolve from.
    /// </summary>
    IFileSystem FileSystem { get; }
}
