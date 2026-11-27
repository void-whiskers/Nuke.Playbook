using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.File.Embedded;

namespace Nuke.Playbook.SqlServer.TestContainers.Files.DatabaseVerification;

[SuppressMessage("Performance", "CA1812", Justification = "Marker class for embedded files")]
internal sealed class DatabaseVerificationScripts : IEmbeddedResourceMarker
{ }

