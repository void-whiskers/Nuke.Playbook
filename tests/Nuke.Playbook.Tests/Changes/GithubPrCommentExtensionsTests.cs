using AwesomeAssertions;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Internal.Github;
using Nuke.Playbook.Internal.Github.Content;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;

namespace Nuke.Playbook.Tests.Changes;

public class GithubPrCommentExtensionsTests
{
    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_RendersSuccessCommentWithReleaseNotes()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes =
            [
                new ReleaseNote
                {
                    IssueId = "123",
                    IssueTitle = "Add support for widgets",
                    IssueUrl = "https://github.com/example/repo/issues/123",
                    Notes = "Added the widget API"
                }
            ],
            Components =
            [
                new ComponentVersion { Name = "Api", BaseVersion = "1.0.0", UpdatedVersion = "1.1.0" }
            ]
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_ReturnsTheFailedBuildTemplate()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, [], [], [], "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_RendersComponentsButIgnoresIssueNotes()
    {
        // the failure template has no {{ReleaseNotes}} placeholder, so the issue notes list never renders even
        // though it's still useful to know what versions of what were involved in the build that failed -
        // {{Components}} is on the failure template, so that part does render
        var withNotes = new ReleaseNotesSummary
        {
            Notes = [new ReleaseNote { IssueId = "1", IssueTitle = "Should not appear", IssueUrl = "https://example.com", Notes = "Should not appear" }],
            Components = [new ComponentVersion { Name = "Api", BaseVersion = "1.0.0" }]
        };

        return Verify(withNotes.ToPrComment<GithubContent>(isSucceeding: false, [], [], [], "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithNoTestOrVerificationData_OmitsThoseSections()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithAllSectionsPassing_RendersClosedGreenDetails()
    {
        // isSucceeding: true should only ever pair with all-green data - a build can't succeed if any of
        // these actually failed, so every section here reports clean
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components = [new ComponentVersion { Name = "Api", BaseVersion = "1.0.0", UpdatedVersion = "1.1.0" }]
        };

        var unitTests = new[]
        {
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.Tests",
                Total = 15,
                Failed = 0,
                Skipped = 0,
                Duration = TimeSpan.FromSeconds(0.28),
            },
        };

        var integrationTests = new[]
        {
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.IntegrationTests",
                Total = 5,
                Failed = 0,
                Skipped = 0,
                Duration = TimeSpan.FromSeconds(1.5),
            },
        };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Inventory",
                Outcome = DatabaseVerificationOutcome.Passed,
                TotalObjects = 8,
                Passed = 8,
                Failed = 0,
                Skipped = 0,
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, unitTests, integrationTests, databaseVerifications, "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_WithFailuresEverywhere_RendersOpenDetailsWithFailures()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var unitTests = new[]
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
        };

        var integrationTests = new[]
        {
            new ProjectTestSummary
            {
                ProjectName = "Nuke.Playbook.IntegrationTests",
                Total = 5,
                Failed = 1,
                Skipped = 0,
                Duration = TimeSpan.FromSeconds(1.5),
                FailedTests = ["Nuke.Playbook.IntegrationTests.SomeIntegrationTests.SomeFailingIntegrationTest"],
            },
        };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Payments",
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Message = "Local database migrations did not execute successfully (DB: Payments)",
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
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, unitTests, integrationTests, databaseVerifications, "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithDatabaseVerificationPassed_RendersClosedGreenDatabaseSection()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Inventory",
                Outcome = DatabaseVerificationOutcome.Passed,
                TotalObjects = 8,
                Passed = 8,
                Failed = 0,
                Skipped = 0,
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], databaseVerifications, "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_WithDatabaseMigrationFailed_RendersOpenDatabaseSectionWithFailureMessage()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Payments",
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Message = "Local database migrations did not execute successfully (DB: Payments)",
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, [], [], databaseVerifications, "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_WithDatabaseSchemaValidationFailed_RendersOpenDatabaseSectionWithFailedObjects()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Orders",
                Outcome = DatabaseVerificationOutcome.SchemaValidationFailed,
                TotalObjects = 12,
                Passed = 10,
                Failed = 2,
                Skipped = 0,
                FailedObjects = ["[dbo].[GetOrder]: not in owned schema"],
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, [], [], databaseVerifications, "[1.1.1-boop.42](https://example.com)"), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithNoOctopusReleases_OmitsSection()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)", []), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithOctopusReleases_RendersReleasesTableForMultipleProjects()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var octopusReleases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Api", Version = "1.1.0", ReferenceName = "Api.Nuget", Emoji = "📦" },
                ],
            },
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Worker",
                Version = "2.0.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-102",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Worker", Version = "2.0.0", ReferenceName = "Worker.Docker", Emoji = "🐳" },
                    new OctopusReleaseArtifact { Name = "Deploy Worker Migrations", Version = "2.0.0", ReferenceName = "Worker.Migrations", Emoji = "📦" },
                ],
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)", octopusReleases), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithAnOctopusReleaseThatWasNotCreated_RendersFailureReasonInDetailColumn()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var octopusReleases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Api", Version = "1.1.0", ReferenceName = "Api.Nuget", Emoji = "📦" },
                ],
            },
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Worker",
                Succeeded = false,
                FailureReason = "Octopus project not found",
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)", octopusReleases), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithOctopusDeployments_RendersDeploymentsColumnOnReleasesTable()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var octopusReleases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Api", Version = "1.1.0", ReferenceName = "Api.Nuget", Emoji = "📦" },
                ],
                Deployments =
                [
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "Staging",
                        Link = "https://octopus.example.com/app#/Spaces-1/projects/api/deployments/releases/1.1.0/deployments/Deployments-201",
                        State = OctopusDeploymentState.InProgress,
                    },
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "QA",
                        Link = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                        State = OctopusDeploymentState.Pending,
                    },
                ],
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)", octopusReleases), "md");
    }

    [Fact]
    public void Github_ToPrComment_WithNoImageScans_HasNoImageScanningSection()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var comment = summary.ToPrComment<GithubContent>(true, [], [], [], "1.1.0-rc.1", imageScans: []);

        comment.Should().NotContain("Image Scanning").And.NotContain("{{");
    }

    [Fact]
    public void Github_ToPrComment_WithACleanScan_HasATickInAnOpenImageScanningSection()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };
        var scans = new[] { new ImageScanSummary { Image = "ghcr.io/org/web:1.1.0-rc.1", Scanner = "Grype" } };

        var comment = summary.ToPrComment<GithubContent>(true, [], [], [], "1.1.0-rc.1", imageScans: scans);

        comment.Should().Contain("<details open>\n<summary>✅ Image Scanning</summary>").And.Contain("### ✅ No vulnerabilities found").And.NotContain("{{");
    }

    [Fact]
    public void Github_ToPrComment_WithFindings_CountsThemOnTheSuccessTemplate_AndOnTheFailureTemplateToo()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };
        var scans = new[]
        {
            new ImageScanSummary
            {
                Image = "ghcr.io/org/web:1.1.0-rc.1",
                Scanner = "Grype",
                Vulnerabilities = [new ImageVulnerability("CVE-2026-1", "Critical", "openssl", "3.0.1", "3.0.2")],
            },
        };

        foreach (var succeeding in new[] { true, false })
        {
            var comment = summary.ToPrComment<GithubContent>(succeeding, [], [], [], "1.1.0-rc.1", imageScans: scans);

            comment.Should().Contain("<summary>⚠️ Image Scanning</summary>").And.Contain("| `web` | 🟥 1 Critical |").And.NotContain("CVE-2026-1").And.NotContain("{{");
        }
    }

    // the whole comment, with the image scans in it: between the testing section and the Octopus releases
    [Fact]
    public Task Github_ToPrComment_WhenSucceeding_WithImageScans_RendersTheSummaryTable()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };
        var scans = new[]
        {
            new ImageScanSummary { Image = "ghcr.io/org/web:1.1.0-rc.1", Scanner = "Grype", Vulnerabilities = [new ImageVulnerability("CVE-2026-1", "High", "openssl", "3.0.1", "3.0.2"), new ImageVulnerability("CVE-2026-2", "Low", "zlib", "1.2", null)], DetailsLink = "https://github.com/o/r/runs/1", ReportLink = "https://github.com/o/r/actions/runs/9#artifacts" },
            new ImageScanSummary { Image = "ghcr.io/org/api:1.1.0-rc.1", Scanner = "Grype", DetailsLink = "https://github.com/o/r/runs/2", ReportLink = "https://github.com/o/r/actions/runs/9#artifacts" },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: true, [], [], [], "[1.1.1-boop.42](https://example.com)", imageScans: scans), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_WithImageScans_RendersTheSummaryTableWithACrossOnTheImageThatFailedTheBuild()
    {
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };
        var scans = new[]
        {
            new ImageScanSummary { Image = "ghcr.io/org/web:1.1.0-rc.1", Scanner = "Grype", Vulnerabilities = [new ImageVulnerability("CVE-2026-1", "Critical", "openssl", "3.0.1", "3.0.2")], FailedBuild = true, DetailsLink = "https://github.com/o/r/runs/1" },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, [], [], [], "[1.1.1-boop.42](https://example.com)", imageScans: scans), "md");
    }

    [Fact]
    public Task Github_ToPrComment_WhenFailing_WithOctopusReleases_RendersOctopusSectionOnTheFailureTemplateToo()
    {
        // Octopus_CreateDeployments can run and create releases/deployments before a later step in the
        // pipeline fails - that's still useful info on the failure comment, not just the success one
        var summary = new ReleaseNotesSummary { Notes = [], Components = [] };

        var unitTests = new[]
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
        };

        var databaseVerifications = new[]
        {
            new DatabaseVerificationSummary
            {
                DatabaseName = "Payments",
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Message = "Local database migrations did not execute successfully (DB: Payments)",
            },
        };

        var octopusReleases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Api", Version = "1.1.0", ReferenceName = "Api.Nuget", Emoji = "📦" },
                ],
                Deployments =
                [
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "Staging",
                        Link = "https://octopus.example.com/app#/Spaces-1/projects/api/deployments/releases/1.1.0/deployments/Deployments-201",
                        State = OctopusDeploymentState.Completed,
                    },
                ],
            },
        };

        return Verify(summary.ToPrComment<GithubContent>(isSucceeding: false, unitTests, [], databaseVerifications, "[1.1.1-boop.42](https://example.com)", octopusReleases), "md");
    }
}
