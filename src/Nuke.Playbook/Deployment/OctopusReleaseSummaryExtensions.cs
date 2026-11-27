using System.Globalization;
using System.Text;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Deployment;

internal static class OctopusReleaseSummaryExtensions
{
    /// <summary>
    /// Renders a "#### {title}" heading followed by a Project/Version/Detail table. Project links to the
    /// project in the Octopus portal (plain text when it couldn't be found), Version links to the created
    /// release. For a successful release, Detail is just "Release Created" when there are no artifacts, or
    /// "Release Created, with packages:" followed by every artifact nested underneath via &lt;br&gt; - each
    /// prefixed with the same per-type emoji shown in the Components table (📦 NuGet, 🐳 Docker, etc, via
    /// <see cref="OctopusReleaseArtifact.Emoji"/>) - when there are. For a release that wasn't created (project
    /// missing, already existed, or the Octopus API call failed), Detail carries the failure reason instead -
    /// split into the same &lt;br&gt; list when the reason itself spans multiple lines (e.g. a raw exception
    /// message) - and Version falls back to "-" when it was never determined. A trailing Deployments column is
    /// only added when at least one release actually has an auto-deploy environment - every environment nested
    /// inside that release's cell via &lt;br&gt; (blank for a release with none). In-progress environments get a
    /// 🏃 prefix, pending ones (no deployment task yet - linked to the release overview page instead) get ⏳ and
    /// "(pending)" appended to the link text, completed ones render as a plain link. Markdown table cells can't
    /// hold a real list, but GitHub renders inline HTML within them. Empty (no heading either) when there are no
    /// releases at all.
    /// </summary>
    public static string ToMarkdown(this IReadOnlyCollection<OctopusReleaseSummary> releases, string title)
    {
        ArgumentNullException.ThrowIfNull(releases);
        if (releases.Count == 0)
        {
            return string.Empty;
        }

        var includeDeployments = releases.Any(r => r.Deployments.Count > 0);

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} {title}");
        sb.AppendLine();
        sb.AppendLine(includeDeployments ? "| Project | Version | Detail | Deployments |" : "| Project | Version | Detail |");
        sb.AppendLine(includeDeployments ? "| --- | --- | --- | --- |" : "| --- | --- | --- |");

        foreach (var release in releases)
        {
            var row = $"| {ProjectCell(release)} | {VersionCell(release)} | {Detail(release)} |";
            if (includeDeployments)
            {
                row += $" {DeploymentsCell(release)} |";
            }

            sb.AppendLine(row);
        }

        return sb.ToString().TrimEnd();
    }

    private static string ProjectCell(OctopusReleaseSummary release) =>
        release.ProjectLink != null ? $"[{release.ProjectName}]({release.ProjectLink})" : release.ProjectName;

    private static string VersionCell(OctopusReleaseSummary release) =>
        release.Succeeded ? $"[{release.Version}]({release.ReleaseLink})" : release.Version ?? "-";

    private static string Detail(OctopusReleaseSummary release)
    {
        if (!release.Succeeded)
        {
            // FailureReason can be a raw exception message with embedded newlines (e.g. Octopus's own
            // "There was a problem with your request." errors, or a plpgsql-check error) - a literal newline
            // inside a table cell breaks the row, so split it into a <br> list the same way a multi-artifact
            // release does, with the warning icon on the message itself. Octopus formats its own bullet
            // points with a leading "-", which is redundant once the line is already indented as a sub-item.
            var lines = (release.FailureReason ?? string.Empty)
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.TrimStart('-', ' '));
            return Markdown.JoinBrList(lines.Select((line, index) => index == 0 ? $"⚠️ {line}" : line));
        }

        if (release.Artifacts.Count == 0)
        {
            return "Release Created";
        }

        var detailLines = release.Artifacts
            .Select(a => $"{a.Emoji} {a.Name} {a.Version} ({a.ReferenceName})")
            .Prepend("Release Created, with packages:");
        return Markdown.JoinBrList(detailLines);
    }

    private static string DeploymentsCell(OctopusReleaseSummary release) =>
        release.Deployments.Count == 0 ? string.Empty : Markdown.JoinBrList(release.Deployments.Select(EnvironmentCell));

    private static string EnvironmentCell(OctopusEnvironmentDeployment deployment) => deployment.State switch
    {
        OctopusDeploymentState.Pending => $"⏳ [{deployment.EnvironmentName}]({deployment.Link}) (Pending)",
        OctopusDeploymentState.InProgress => $"🏃 [{deployment.EnvironmentName}]({deployment.Link}) (In Progress)",
        OctopusDeploymentState.Failed => $"❌ [{deployment.EnvironmentName}]({deployment.Link}) (Not Deployed)",
        _ => $"✅ [{deployment.EnvironmentName}]({deployment.Link}) (Completed)",
    };
}
