namespace Nuke.Playbook.Versioning;

public record PrInfo(string Source, string Target, string PrId, string BuildNumber, IReadOnlySet<string> Labels);
