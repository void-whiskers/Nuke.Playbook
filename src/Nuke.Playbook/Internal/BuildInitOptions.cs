using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Extension;

namespace Nuke.Playbook.Internal;

/// <summary>
/// The handful of values known at Build.For(name).With...().Run&lt;T&gt;() time, before Nuke has
/// constructed the build instance or bound any [Parameter]. Passed as one argument to
/// IBase.Initialise(...) rather than four loose parameters.
/// </summary>
internal sealed class BuildInitOptions
{
    public required string Name { get; init; }
    public required IArtGallery Gallery { get; init; }
    public required bool StaticVersioning { get; init; }
    public required string? SbomPackageId { get; init; }

    public required AbsolutePath RootDirectory { get; init; }

    /// <summary>
    /// The file system the whole build uses - registered in the container and handed to plugins through
    /// IPluginContext. Real disk unless the end-to-end harness says otherwise; it has to come in here rather
    /// than be replaced in the container later, because plugins capture it while registering.
    /// </summary>
    public IFileSystem? FileSystem { get; init; }

    /// <summary>
    /// Pins the tone of the automated PR comments, which is otherwise picked at random for every build. For the
    /// end-to-end harness, so a run does not depend on the draw.
    /// </summary>
    public Tone? Tone { get; init; }

    /// <summary>
    /// Plugins that run after every plugin generated onto the build definition, so they can replace anything
    /// those registered (or CoreBoot did) - for the end-to-end harness to swap in fakes. Empty for a real build.
    /// </summary>
    public IReadOnlyList<PluginRegistration> AdditionalPlugins { get; init; } = [];
}
