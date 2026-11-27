using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using Nuke.Playbook.File.Embedded;

namespace Nuke.Playbook.Tests.Changes.ContentRendering;

[PublicAPI]
[SuppressMessage("Performance", "CA1812", Justification = "Marker class for embedded files")]
internal sealed class ContentRenderingFiles : IEmbeddedResourceMarker
{ }
