namespace Nuke.Playbook.DotNet.EntityFramework;

/// <summary>The one service interface for this component library - EntityFrameworkScaffold's target body calls this directly.</summary>
internal interface IEntityFrameworkService
{
    Task ScaffoldAsync();
}
