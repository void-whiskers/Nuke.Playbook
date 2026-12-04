using Nuke.Common.IO;

namespace Nuke.Playbook.Docker.Scanning;

/// <summary>An image a build made, as a scanner is given it.</summary>
/// <param name="Image">The image's name and tag, as it is in the registry.</param>
/// <param name="Version">The version the build gave it.</param>
/// <param name="Archive">The image saved as an archive file, the same file for every scanner and for the bill of materials. Nothing may be written to it or next to it.</param>
public sealed record ImageToScan(string Image, string Version, AbsolutePath Archive);
