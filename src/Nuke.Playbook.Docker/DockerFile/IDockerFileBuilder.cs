namespace Nuke.Playbook.Docker.DockerFile;

public interface IDockerFileBuilder
{
    IDockerFileBuilder WithLabel(params string[] labels);
    IDockerFileBuilder WithLabels(IEnumerable<string> labels);

    IDockerFileBuilder WithTag(params string[] tags);
    IDockerFileBuilder WithTags(IEnumerable<string> tags);

    IDockerFileBuilder WithBuildArg(params string[] buildArgs);
    IDockerFileBuilder WithBuildArgs(IEnumerable<string> buildArgs);
}
