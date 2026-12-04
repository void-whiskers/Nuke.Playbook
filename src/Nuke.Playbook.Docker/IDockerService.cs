namespace Nuke.Playbook.Docker;

/// <summary>The one service interface for this component library - every IDocker target's body calls straight into this.</summary>
internal interface IDockerService
{
    void Login(string username, string token);
    void BuildBaseImages();
    void BuildAppImages();
    void PublishImages();
    void Promote();
    void GenerateSboms();
    void ScanImages();
}
