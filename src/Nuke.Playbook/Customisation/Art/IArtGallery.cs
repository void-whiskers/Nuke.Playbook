namespace Nuke.Playbook.Customisation.Art;

public interface IArtGallery
{
    string AsciiArt { get; }

    string ReleaseAsciiArt { get; }

    string HotfixBumpAsciiArt { get; }

    string HotfixAsciiArt { get; }

    string ReleaseNotesAsciiArt { get; }

    string FailureAsciiArt { get; }

    /// <summary>The art for cutting a major branch; a gallery that has none of its own uses its release art.</summary>
    string MajorBumpAsciiArt => this.ReleaseAsciiArt;

    /// <summary>The art for the build that <paramref name="context"/> describes.</summary>
    string Choose(ArtContext context);
}
