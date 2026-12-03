namespace Nuke.Playbook.DotNet;

/// <summary>The one service interface for this component library - every IDotNet target's body calls straight into this.</summary>
internal interface IDotNetService
{
    void CreateSolutions();
    void ApplyVersioning();
    void Format(bool applyFixes);
    void Restore();
    void Compile();
    void Publish();
    void RunUnitTests(bool generateCoverageReport);
    void RunIntegrationTests(bool generateCoverageReport);
    void GenerateSbom(bool everything);
    void NugetPack();
    void NugetPush(string? nugetFeed, string? nugetToken);
    Task PromoteAsync(string? nugetFeed, string? nugetToken);
}
