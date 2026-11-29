using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.File.Embedded;

namespace Nuke.Playbook.Postgres.TestContainers.Files.PlpgsqlCheckImage;

[SuppressMessage("Performance", "CA1812", Justification = "Marker class for embedded files")]
internal sealed class PlpgsqlCheckImageFiles : IEmbeddedResourceMarker
{ }
