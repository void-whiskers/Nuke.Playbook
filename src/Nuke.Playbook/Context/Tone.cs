namespace Nuke.Playbook.Context;

/// <summary>
/// The narrative flavour applied to the automated PR comments (build started/completed/failed). Chosen at
/// random when the build context is constructed (<see cref="Nuke.Playbook.Internal.InternalBuildContext"/>) -
/// the enum member name doubles as the embedded resource folder name under Internal/Github/Content, so
/// renaming a member requires renaming its folder.
/// </summary>
public enum Tone
{
    Regular,
    OppositeDay,
    Medieval,
    SciFi,
    Western,
    NineteenTwenties,
    SuperHero,
    Haiku,
    Enterprise,
    Nature,
    Vogon,

    // Rare
    Alien,
    Klingon,
    Tina,
    // One specific day only
    Pirate,
}
