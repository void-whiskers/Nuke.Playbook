namespace Nuke.Playbook.Exceptions;

/// <summary>Base for failures the build reports to the user, as opposed to bugs in the build.</summary>
public class PlaybookException : Exception
{
    public PlaybookException()
    {
    }

    public PlaybookException(string message)
        : base(message)
    {
    }

    public PlaybookException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
