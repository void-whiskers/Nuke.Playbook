namespace Nuke.Playbook.Exceptions;

/// <summary>The release workflow cannot continue from the repository's current state.</summary>
public sealed class ReleaseWorkflowException : PlaybookException
{
    public ReleaseWorkflowException()
    {
    }

    public ReleaseWorkflowException(string message)
        : base(message)
    {
    }

    public ReleaseWorkflowException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
