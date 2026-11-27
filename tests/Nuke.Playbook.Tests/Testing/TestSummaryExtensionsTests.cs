using AwesomeAssertions;
using Nuke.Playbook.Testing;

namespace Nuke.Playbook.Tests.Testing;

public class TestSummaryExtensionsTests
{
    [Fact]
    public void ToMarkdown_WithNoProjects_ReturnsEmptyString()
    {
        var markdown = Array.Empty<ProjectTestSummary>().ToMarkdown("Unit Tests");

        markdown.Should().BeEmpty();
    }

    [Fact]
    public Task ToMarkdown_WithProjectsIncludingFailures_RendersBulletsAndFailedTests()
    {
        var projects = new[]
        {
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.Tests",
                Total = 15,
                Failed = 1,
                Skipped = 0,
                Duration = TimeSpan.FromSeconds(0.28),
                FailedTests = ["Nuke.Playbook.Tests.Changes.SomeTests.SomeFailingTest"],
            },
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.OtherTests",
                Total = 8,
                Failed = 0,
                Skipped = 1,
                Duration = TimeSpan.FromSeconds(0.05),
            },
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.IntegrationTests",
                Total = 12,
                Failed = 3,
                Skipped = 1,
                Duration = TimeSpan.FromSeconds(1.42),
                FailedTests =
                [
                    "Nuke.Playbook.IntegrationTests.Db.ConnectionTests.OpensConnection",
                    "Nuke.Playbook.IntegrationTests.Db.ConnectionTests.RetriesOnTransientFailure",
                    "Nuke.Playbook.IntegrationTests.Api.HealthCheckTests.ReturnsHealthy",
                ],
            },
        };

        return Verify(projects.ToMarkdown("Unit Tests"), "md");
    }

    [Fact]
    public void ToMarkdown_WithNoDatabases_ReturnsEmptyString()
    {
        var markdown = Array.Empty<DatabaseVerificationSummary>().ToMarkdown("Database Verification");

        markdown.Should().BeEmpty();
    }

    [Fact]
    public Task ToMarkdown_WithDatabasesForEachOutcome_RendersOutcomeAwareDetailCells()
    {
        var databases = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Payments",
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Message = "Local database migrations did not execute successfully (DB: Payments)",
                Duration = TimeSpan.FromSeconds(3.1),
            },
            new DatabaseVerificationSummary
            {
                DatabaseName = "Orders",
                Outcome = DatabaseVerificationOutcome.SchemaValidationFailed,
                TotalObjects = 12,
                Passed = 10,
                Failed = 2,
                Skipped = 0,
                FailedObjects = ["[dbo].[GetOrder]: not in owned schema"],
                Duration = TimeSpan.FromSeconds(5.42),
            },
            new DatabaseVerificationSummary
            {
                DatabaseName = "Inventory",
                Outcome = DatabaseVerificationOutcome.Passed,
                TotalObjects = 8,
                Passed = 8,
                Failed = 0,
                Skipped = 0,
                Duration = TimeSpan.FromSeconds(4.87),
            },
        };

        return Verify(databases.ToMarkdown("Database Verification"), "md");
    }
}
