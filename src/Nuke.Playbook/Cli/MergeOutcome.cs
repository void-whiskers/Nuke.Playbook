namespace Nuke.Playbook.Cli;

/// <summary>What merging one branch into another on the host came to.</summary>
public enum MergeOutcome
{
    /// <summary>A merge commit was made.</summary>
    Merged,

    /// <summary>The branch already had everything in the other: nothing to merge.</summary>
    AlreadyUpToDate,

    /// <summary>The two branches conflict, so a person has to resolve it.</summary>
    Conflict,
}
