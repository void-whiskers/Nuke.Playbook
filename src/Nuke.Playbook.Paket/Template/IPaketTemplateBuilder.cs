using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Template;

public interface IPaketTemplateBuilder
{
    IPaketTemplateBuilder WithFiles(params string[] files);
    IPaketTemplateBuilder WithDeps(params string[] dependencies);
    IPaketTemplateBuilder WithOptions(params string[] options);
    IPaketTemplateBuilder WithDesciption(string description);
    IPaketTemplateBuilder WithName(string name);
    IPaketTemplateBuilder WithAuthor(string author);
    IPaketTemplateBuilder WithVersion(Version version);
    IPaketTemplateBuilder WithSubPath(string subPath);
}
