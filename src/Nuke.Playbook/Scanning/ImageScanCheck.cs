using Nuke.Playbook.Cli;

namespace Nuke.Playbook.Scanning;

/// <summary>A check on a commit that lists what a scanner found in one image.</summary>
/// <param name="Name">What the check is called.</param>
/// <param name="Title">The line beside it.</param>
/// <param name="Summary">A line or two above the list.</param>
/// <param name="Text">The list, as markdown.</param>
/// <param name="Conclusion">Whether it passed.</param>
public sealed record ImageScanCheck(string Name, string Title, string Summary, string Text, CheckRunConclusion Conclusion);
