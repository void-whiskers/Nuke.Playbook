namespace Nuke.Playbook.Octopus;

/// <summary>
/// Lazy, always-resolvable access to OctopusSettings - registered unconditionally by IOctopusDeployment's Register
/// (unlike OctopusSettings itself, which is only registered when Octopus is actually configured for
/// this build: IsServerBuild || LocalOctopus). Exists so IOctopusApiClientFactory (and anything else
/// with a hard constructor dependency on Octopus config) can be constructed - and pass
/// container.Verify() - even on a build that never touches Octopus. Accessing Settings throws the
/// same "not configured" signal the old OctopusContext getters implicitly relied on, but only when
/// actually touched.
/// </summary>
internal interface IOctopusSettingsProvider
{
    OctopusSettings Settings { get; }
}
