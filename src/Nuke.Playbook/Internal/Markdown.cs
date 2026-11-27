namespace Nuke.Playbook.Internal;

internal static class Markdown
{
    // shared heading level for every section rendered into release notes / PR comment markdown, so it stays
    // consistent across ReleaseNotesExtensions and TestSummaryExtensions
    internal const string SectionHeading = "####";

    // downwards-then-rightwards arrow, marking every line after the first as a sub-item of it
    private const string BrListArrow = "↳ ";

    /// <summary>
    /// Joins table-cell lines with &lt;br&gt;, prefixing every line after the first with <see cref="BrListArrow"/>
    /// so it reads as a sub-list under the first line rather than a flat blob of text - markdown table cells
    /// can't hold a real nested list, but GitHub renders inline HTML within them.
    /// </summary>
    internal static string JoinBrList(IEnumerable<string> lines) =>
        string.Join("<br>", lines.Select((line, index) => index == 0 ? line : $"{BrListArrow}{line}"));
}
