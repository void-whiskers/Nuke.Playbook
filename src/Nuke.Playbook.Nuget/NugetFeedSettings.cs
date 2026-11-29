namespace Nuke.Playbook.Nuget;

/// <summary>
/// The Nuget feed and token the build was given (NugetFeed/NugetToken), as registered by INuget. Registered whether or not they
/// are there - promotion checks for that and says so, rather than the container failing to build - so either can be null.
/// </summary>
internal sealed record NugetFeedSettings(string? Feed, string? Token);
