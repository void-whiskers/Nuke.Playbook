using Nuke.Playbook.Meta;

namespace Nuke.Playbook.Component;

public interface IBuildComponent
{
    void CreateActions(MetaFileContext context);
}
