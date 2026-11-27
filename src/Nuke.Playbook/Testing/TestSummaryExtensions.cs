using System.Globalization;
using System.Text;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Testing;

internal static class TestSummaryExtensions
{
    /// <summary>
    /// Renders a "#### {title} ({total duration}s total)" heading followed by a Project/Status/Duration
    /// table. Failed tests (if any) are nested inside the Status cell via &lt;br&gt; - markdown table cells
    /// can't hold a real list, but GitHub renders inline HTML within them. Empty (no heading either) when
    /// there are no projects.
    /// </summary>
    public static string ToMarkdown(this IReadOnlyCollection<ProjectTestSummary> projects, string title)
    {
        ArgumentNullException.ThrowIfNull(projects);
        if (projects.Count == 0)
        {
            return string.Empty;
        }

        var totalDuration = projects.Aggregate(TimeSpan.Zero, (total, project) => total + project.Duration);

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} {title} ({totalDuration.TotalSeconds:0.##}s total)");
        sb.AppendLine();
        sb.AppendLine("| Project | Status | Duration |");
        sb.AppendLine("| --- | --- | --- |");

        foreach (var project in projects)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {project.ProjectName} | {ProjectStatus(project)} | {project.Duration.TotalSeconds:0.##}s |");
        }

        return sb.ToString().TrimEnd();
    }

    private static string ProjectStatus(ProjectTestSummary project)
    {
        var status = project.Failed > 0
            ? $"❌ {project.Failed} failed, ✅ {project.Total - project.Failed - project.Skipped} passed, ❓ {project.Skipped} skipped"
            : $"✅ {project.Total - project.Skipped} passed, ❓ {project.Skipped} skipped";

        var lines = new List<string> { status };

        foreach (var failedTest in project.FailedTests)
        {
            var name = failedTest.StartsWith($"{project.ProjectName}.", StringComparison.Ordinal)
                ? failedTest[(project.ProjectName.Length + 1)..]
                : failedTest;

            lines.Add(name);
        }

        return Markdown.JoinBrList(lines);
    }

    /// <summary>
    /// Renders a "#### {title} ({total duration}s total)" heading followed by a Database/Detail/Duration
    /// table - the ✅/❌ lives at the start of Detail, same as the Status column on the Unit/Integration Tests
    /// table, rather than next to the database name. Detail carries the object-count summary (the "failed"
    /// count is only mentioned when there's actually a failure, matching how the tests table omits it too),
    /// with any failed objects nested inside the same cell via &lt;br&gt; (markdown table cells can't hold a
    /// real list, but GitHub renders inline HTML within them). A
    /// <see cref="DatabaseVerificationOutcome.MigrationFailed"/> database never reached schema verification, so
    /// Detail is just the failure message rather than object counts. Empty (no heading either) when there are
    /// no databases.
    /// </summary>
    public static string ToMarkdown(this IReadOnlyCollection<DatabaseVerificationSummary> databases, string title)
    {
        ArgumentNullException.ThrowIfNull(databases);
        if (databases.Count == 0)
        {
            return string.Empty;
        }

        var totalDuration = databases.Aggregate(TimeSpan.Zero, (total, database) => total + database.Duration);

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} {title} ({totalDuration.TotalSeconds:0.##}s total)");
        sb.AppendLine();
        sb.AppendLine("| Database | Detail | Duration |");
        sb.AppendLine("| --- | --- | --- |");

        foreach (var database in databases)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {database.DatabaseName} | {DatabaseDetail(database)} | {database.Duration.TotalSeconds:0.##}s |");
        }

        return sb.ToString().TrimEnd();
    }

    private static string DatabaseDetail(DatabaseVerificationSummary database)
    {
        if (database.Outcome == DatabaseVerificationOutcome.MigrationFailed)
        {
            return $"❌ Migration failed - {database.Message}";
        }

        var statusEmoji = database.Outcome == DatabaseVerificationOutcome.Passed ? "✅" : "❌";
        var summary = database.Failed > 0
            ? $"{statusEmoji} {database.TotalObjects} objects, {database.Failed} failed, {database.Passed} passed, {database.Skipped} skipped"
            : $"{statusEmoji} {database.TotalObjects} objects, {database.Passed} passed, {database.Skipped} skipped";

        var lines = new List<string> { summary };

        lines.AddRange(database.FailedObjects.Select(failedObject => $"❌ {failedObject}"));

        return Markdown.JoinBrList(lines);
    }
}
