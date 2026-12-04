namespace Nuke.Playbook.Docker.Scanning;

/// <summary>How serious a vulnerability found in an image is, from least to most. A scanner that cannot say gives <see cref="Unknown"/>, which never fails a build.</summary>
public enum Severity
{
    Unknown = 0,
    Negligible = 1,
    Low = 2,
    Medium = 3,
    High = 4,
    Critical = 5,
}
