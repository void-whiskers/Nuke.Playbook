namespace Nuke.Playbook.Docker;

/// <summary>The one service interface for this component library - every IDocker target's body calls straight into this.</summary>
internal interface IDockerService
{
    void Login(string username, string token);
    void BuildBaseImages(bool forPush);
    void BuildAppImages(bool forPush);
    void PublishImages();
    void Promote();
    void CheckImages(bool makeSboms, bool scan);
    void CheckReleaseImages(bool makeSboms, bool scan);
}
