using Nuke.Playbook.Exceptions;

namespace Nuke.Playbook.Sql.TestContainers.Exceptions;

internal class VerificationFailedException : PlaybookException
{
    public VerificationFailedException()
    {
    }

    public VerificationFailedException(string message)
        : base(message)
    {
    }

    public VerificationFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
