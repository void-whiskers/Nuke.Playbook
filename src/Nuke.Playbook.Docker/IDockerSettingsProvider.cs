namespace Nuke.Playbook.Docker;

/// <summary>
/// Lazy, always-resolvable access to DockerSettings - registered unconditionally by IDocker's Register
/// (unlike DockerSettings itself, which is only registered when Docker is actually configured for
/// this build: IsServerBuild || CanRunDockerLocally). Exists so DockerImage (and anything
/// constructing one - DockerComponent, DotnetComponent, SqlComponent) can be given this at
/// construction time instead of reaching into IBase's static container access internally, which is what made
/// DockerImage's identity properties impossible to exercise in a plain-new-plus-fakes unit test.
/// Accessing Settings throws the same "not configured" signal DockerContext.DockerPushRegistry
/// used to, but only when actually touched - a local build that never builds/pushes a docker image
/// still works without DockerRegistry ever being set.
/// </summary>
internal interface IDockerSettingsProvider
{
    DockerSettings Settings { get; }

    /// <summary>The settings, or null when docker was never set up (this does not throw, unlike <see cref="Settings"/>).</summary>
    DockerSettings? ConfiguredSettings => this.Settings;
}
