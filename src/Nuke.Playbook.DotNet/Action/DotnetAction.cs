using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.DotNet.Action;

public abstract class DotnetAction : BuildAction
{
    public required AbsolutePath ProjectFile { get; init; }
}
