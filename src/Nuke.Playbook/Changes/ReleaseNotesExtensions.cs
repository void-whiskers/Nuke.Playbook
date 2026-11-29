using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Nuke.Common.Utilities;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Changes;

public static class ReleaseNotesExtensions
{
    // matches a markdown bullet ("-", "*", "+") or ordered list marker ("1.", "2)") at the start of a line
    private static readonly Regex _bulletLinePattern = new(@"^(?:[-*+]|\d+[.)])\s+", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Renders a <see cref="ReleaseNotesSummary"/> as markdown - reused for the release tag annotation,
    /// the GitHub Release body, PR comments and Octopus release notes. Artifacts are omitted by default
    /// (e.g. not wanted in a PR comment); pass includeArtifacts: true for the release tag/GitHub Release.
    /// </summary>
    public static string ToMarkdown(this ReleaseNotesSummary summary, bool includeArtifacts = false)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var sb = new StringBuilder();

        AppendNotesList(sb, summary);
        AppendComponentsAndArtifacts(sb, summary, includeArtifacts);

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Just the per-issue blockquotes (or the "no issues" fallback) - no heading, for callers (e.g. the PR
    /// comment, or the Octopus release notes) that supply their own wrapper rather than using the combined
    /// <see cref="ToMarkdown"/>.
    /// </summary>
    public static string ToReleaseNotesMarkdown(this ReleaseNotesSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var sb = new StringBuilder();
        AppendNotesList(sb, summary);
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Just the Changed/Unchanged Components and Artifacts tables - for callers that render the issue list
    /// separately (e.g. inside its own details/summary wrapper) from the component version tables.
    /// </summary>
    internal static string ToComponentsMarkdown(this ReleaseNotesSummary summary, bool includeArtifacts)
    {
        var sb = new StringBuilder();
        AppendComponentsAndArtifacts(sb, summary, includeArtifacts);
        return sb.ToString().TrimEnd();
    }

    private static void AppendNotesList(StringBuilder sb, ReleaseNotesSummary summary)
    {
        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} Release Notes");
        sb.AppendLine();

        if (summary.Notes.Count > 0)
        {
            var isFirst = true;
            foreach (var note in summary.Notes)
            {
                if (!isFirst)
                {
                    sb.AppendLine();
                }

                isFirst = false;

                sb.AppendLine(CultureInfo.InvariantCulture, $"> [#{note.IssueId} {note.IssueTitle}]({note.IssueUrl})");

                foreach (var line in RenderNoteContent(note.Notes))
                {
                    sb.AppendLine(line.Length == 0 ? ">" : $"> {line}");
                }
            }
        }
        else
        {
            sb.AppendLine("_No issues were linked in this change set._");
        }
    }

    private static void AppendComponentsAndArtifacts(StringBuilder sb, ReleaseNotesSummary summary, bool includeArtifacts)
    {
        var changed = OrderByPrimaryArtifactType(summary.Components.Where(c => c.HasChanged));
        var unchanged = OrderByPrimaryArtifactType(summary.Components.Where(c => !c.HasChanged));

        // every artifact across all components (changed or not) with the version this build produced for it,
        // grouped by type alphabetically then by component name within each type
        var artifacts = includeArtifacts
            ? summary.Components.SelectMany(c => c.Artifacts.Select(a => (Component: c, Artifact: a)))
                .OrderBy(x => x.Artifact.Type, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Component.Name, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

        if (changed.Count == 0 && unchanged.Count == 0 && artifacts.Count == 0)
        {
            // nothing to show at all - not even the umbrella heading (this is also called standalone, via
            // ToComponentsMarkdown, where an empty result means the whole section vanishes)
            return;
        }

        if (sb.Length > 0)
        {
            sb.AppendLine();
        }

        AppendChangedComponents(sb, changed, includeArtifacts);
        AppendUnchangedComponents(sb, unchanged, includeArtifacts, followsChanged: changed.Count > 0);
        AppendArtifacts(sb, artifacts, followsComponents: changed.Count > 0 || unchanged.Count > 0);
    }

    private static void AppendChangedComponents(StringBuilder sb, List<ComponentVersion> changed, bool includeArtifacts)
    {
        if (changed.Count == 0)
        {
            return;
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} Changed Components");
        sb.AppendLine();
        sb.AppendLine("| Component | From | To |");
        sb.AppendLine("| --- | --- | --- |");
        foreach (var component in changed)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {ComponentLabel(component, includeArtifacts)} | {Cell(component.BaseVersion)} | {Cell(component.UpdatedVersion)} |");
        }
    }

    private static void AppendUnchangedComponents(StringBuilder sb, List<ComponentVersion> unchanged, bool includeArtifacts, bool followsChanged)
    {
        if (unchanged.Count == 0)
        {
            return;
        }

        if (followsChanged)
        {
            sb.AppendLine();
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} Unchanged Components");
        sb.AppendLine();
        sb.AppendLine("| Component | Version |");
        sb.AppendLine("| --- | --- |");
        foreach (var component in unchanged)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {ComponentLabel(component, includeArtifacts)} | {Cell(component.BaseVersion)} |");
        }
    }

    private static void AppendArtifacts(StringBuilder sb, List<(ComponentVersion Component, ComponentArtifact Artifact)> artifacts, bool followsComponents)
    {
        if (artifacts.Count == 0)
        {
            return;
        }

        if (followsComponents)
        {
            sb.AppendLine();
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} Artifacts");
        sb.AppendLine();
        sb.AppendLine("| Artifact | Type | Version |");
        sb.AppendLine("| --- | --- | --- |");
        foreach (var (component, artifact) in artifacts.Where((c, a) => c.Component.HasChanged))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {artifact.Emoji} {Cell(artifact.Reference)} | {Cell(artifact.Type)} | {Cell(component.Version)} |");
        }
    }

    /// <summary>
    /// Renders an issue's free-form notes as a nested bullet list (to sit inside that issue's blockquote):
    /// each non-empty line becomes a sub bullet, lines that are themselves a bullet/numbered list are
    /// nested one level deeper, empty lines are dropped, and multi-line code fences stay attached to
    /// whichever bullet precedes them rather than becoming bullets of their own.
    /// </summary>
    private static IEnumerable<string> RenderNoteContent(string notes)
    {
        const string bulletIndent = "";
        const string subBulletIndent = "  ";

        var inCodeBlock = false;
        var currentIndent = bulletIndent;

        foreach (var rawLine in notes.SplitLineBreaks())
        {
            var trimmed = rawLine.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCodeBlock = !inCodeBlock;
                yield return $"{currentIndent}{trimmed}";
                continue;
            }

            if (inCodeBlock)
            {
                yield return trimmed.Length == 0 ? string.Empty : $"{currentIndent}{rawLine.TrimEnd()}";
                continue;
            }

            if (trimmed.Length == 0)
            {
                continue;
            }

            if (_bulletLinePattern.IsMatch(trimmed))
            {
                currentIndent = subBulletIndent;
                yield return $"{subBulletIndent}- {_bulletLinePattern.Replace(trimmed, string.Empty)}";
            }
            else
            {
                currentIndent = bulletIndent;
                yield return $"{bulletIndent}- {trimmed}";
            }
        }
    }

    // groups components by their "primary" artifact type (the alphabetically-first type among their
    // artifacts, so multi-artifact components land in a single, deterministic group without needing a
    // hardcoded type-priority list) so components producing the same kind of thing sit together; components
    // with no artifacts at all sort after every typed group, then everything is tie-broken by name
    private static List<ComponentVersion> OrderByPrimaryArtifactType(IEnumerable<ComponentVersion> components) =>
        components
            .OrderBy(c => c.Artifacts.Count == 0)
            .ThenBy(PrimaryArtifactType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string PrimaryArtifactType(ComponentVersion component) =>
        component.Artifacts.Count == 0
            ? string.Empty
            : component.Artifacts.Select(a => a.Type).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).First();

    // component name, with its artifacts listed alongside when it has any. When a separate Artifacts table is
    // also being rendered (includeArtifacts: true) the reference/version detail lives there, so just the
    // emojis go inline here; otherwise each artifact gets its own "{emoji} {reference}" line via <br>, since
    // this is the only place that artifact is going to show up.
    private static string ComponentLabel(ComponentVersion component, bool includeArtifacts)
    {
        if (component.Artifacts.Count == 0)
        {
            return Cell(component.Name);
        }

        if (includeArtifacts)
        {
            return $"{Cell(component.Name)} {string.Join(" ", component.Artifacts.Select(a => a.Emoji))}";
        }

        var lines = new List<string> { Cell(component.Name) };
        lines.AddRange(component.Artifacts.Select(a => $"{a.Emoji} {Cell(a.Reference)}"));
        return Markdown.JoinBrList(lines);
    }

    // markdown tables use '|' as the column delimiter, so any in a cell value must be escaped
    private static string Cell(string? value) => (value ?? string.Empty).Replace("|", "\\|", StringComparison.Ordinal);
}
