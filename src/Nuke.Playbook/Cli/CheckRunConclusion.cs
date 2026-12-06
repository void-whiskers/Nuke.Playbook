namespace Nuke.Playbook.Cli;

/// <summary>How a check run ended.</summary>
public enum CheckRunConclusion
{
    /// <summary>Nothing to report.</summary>
    Success,

    /// <summary>Something to read, that is not a failure.</summary>
    Neutral,

    /// <summary>It found what fails the build.</summary>
    Failure,
}
