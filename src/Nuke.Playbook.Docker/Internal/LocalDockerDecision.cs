namespace Nuke.Playbook.Docker.Internal;

/// <param name="Enabled">Docker builds run on this local build.</param>
/// <param name="Unavailable">Docker would have run, but is not available on this machine.</param>
/// <param name="AutoDetected"><c>--localDockerPush</c> was not given: docker is on because it is available.</param>
internal readonly record struct LocalDockerDecision(bool Enabled, bool Unavailable, bool AutoDetected);
