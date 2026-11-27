using System.Diagnostics.CodeAnalysis;
using Xunit;

namespace Nuke.Playbook.Docker.Tests.Cli;

/// <summary>
/// The docker contract tests share one sandbox and so run one class at a time: the sandbox points the whole process at its own docker config and
/// builder through environment variables, which two sandboxes (or two classes) running side by side would overwrite in each other.
/// </summary>
[CollectionDefinition(Name)]
[SuppressMessage("Design", "CA1515", Justification = "xunit needs a collection definition to be public")]
[SuppressMessage("Naming", "CA1711", Justification = "xunit names the definition class for the collection it defines")]
public sealed class DockerCollection : ICollectionFixture<DockerSandbox>
{
    public const string Name = "docker sandbox";
}
