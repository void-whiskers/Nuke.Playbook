using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.File.Embedded;

[SuppressMessage("Design", "CA1040", Justification = "A marker interface: embedded resources are located by the marker implementer's assembly and namespace")]
public interface IEmbeddedResourceMarker { }
