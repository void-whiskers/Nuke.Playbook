namespace Nuke.Playbook.Nuget;

/// <summary>
/// The NuGet v3 feed of its own that the software bills of materials package goes to when the build has no Octopus plugin to put it in - the feed type for
/// <c>INugetService&lt;SbomFeed&gt;</c>.
/// </summary>
public sealed class SbomFeed;
