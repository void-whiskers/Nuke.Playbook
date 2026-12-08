namespace Nuke.Playbook.Exceptions;

/// <summary>The repository or its meta files cannot be built as configured (missing or invalid settings, unusable files).</summary>
public sealed class BuildConfigurationException : PlaybookException
{
    public BuildConfigurationException()
    {
    }

    public BuildConfigurationException(string message)
        : base(message)
    {
    }

    public BuildConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
