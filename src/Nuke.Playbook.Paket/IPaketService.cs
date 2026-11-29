namespace Nuke.Playbook.Paket;

/// <summary>The one service interface for this component library - every IPaket target's body calls straight into this.</summary>
internal interface IPaketService
{
    void PrepareTemplateFiles();
    void Pack();
    void NugetPush(string? nugetFeed, string? nugetToken);
    Task PromoteAsync(string? nugetFeed, string? nugetToken);
}
