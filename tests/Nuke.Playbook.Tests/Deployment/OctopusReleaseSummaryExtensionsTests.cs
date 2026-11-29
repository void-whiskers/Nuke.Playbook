using AwesomeAssertions;
using Nuke.Playbook.Deployment;

namespace Nuke.Playbook.Tests.Deployment;

public class OctopusReleaseSummaryExtensionsTests
{
    [Fact]
    public void ToMarkdown_WithNoReleases_ReturnsEmptyString()
    {
        var markdown = Array.Empty<OctopusReleaseSummary>().ToMarkdown("Octopus Releases");

        markdown.Should().BeEmpty();
    }

    [Fact]
    public Task ToMarkdown_WithMultipleProjects_RendersProjectRowsWithArtifactLists()
    {
        var releases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                ProjectLink = "https://octopus.example.com/app#/Spaces-1/projects/api",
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
                ProjectLink = "https://octopus.example.com/app#/Spaces-1/projects/worker",
                Version = "2.0.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-102",
                Artifacts =
                [
                    new OctopusReleaseArtifact { Name = "Deploy Worker", Version = "2.0.0", ReferenceName = "Worker.Docker", Emoji = "🐳" },
                    new OctopusReleaseArtifact { Name = "Deploy Worker Migrations", Version = "2.0.0", ReferenceName = "Worker.Migrations", Emoji = "📦" },
                ],
            },
        };

        return Verify(releases.ToMarkdown("Octopus Releases"), "md");
    }

    [Fact]
    public Task ToMarkdown_WithNoArtifacts_RendersReleaseCreatedWithoutPackagesList()
    {
        var releases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
            },
        };

        return Verify(releases.ToMarkdown("Octopus Releases"), "md");
    }

    [Fact]
    public Task ToMarkdown_WithSuccessesAndFailures_RendersFailureReasonInDetailColumn()
    {
        var releases = new[]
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
                Succeeded = false,
                FailureReason = "Release already exists for this version",
            },
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "GhostProject",
                Succeeded = false,
                FailureReason = "Octopus project not found",
            },
        };

        return Verify(releases.ToMarkdown("Octopus Releases"), "md");
    }

    [Fact]
    public Task ToMarkdown_WithMultiLineFailureReason_RendersFailureReasonAsBrList()
    {
        var releases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                Version = "1.1.0",
                Succeeded = false,
                FailureReason = "There was a problem with your request.\n\n - No package version was specified for Database:package\n\n",
            },
        };

        return Verify(releases.ToMarkdown("Octopus Releases"), "md");
    }

    [Fact]
    public void ToMarkdown_WithNoDeployments_DoesNotIncludeDeploymentsColumn()
    {
        var releases = new[]
        {
            new OctopusReleaseSummary { Space = "Default", ProjectName = "Api", Version = "1.1.0", ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101" },
        };

        var markdown = releases.ToMarkdown("Octopus Releases");

        markdown.Should().NotContain("Deployments");
    }

    [Fact]
    public Task ToMarkdown_WithDeployments_RendersDeploymentsColumnWithEmojiAndPendingSuffixPerState()
    {
        var releases = new[]
        {
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Api",
                ProjectLink = "https://octopus.example.com/app#/Spaces-1/projects/api",
                Version = "1.1.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-101",
                Deployments =
                [
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "Staging",
                        Link = "https://octopus.example.com/app#/Spaces-1/projects/api/deployments/releases/1.1.0/deployments/Deployments-201",
                        State = OctopusDeploymentState.Completed,
                    },
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "QA",
                        Link = "https://octopus.example.com/app#/Spaces-1/projects/api/deployments/releases/1.1.0/deployments/Deployments-202",
                        State = OctopusDeploymentState.InProgress,
                    },
                ],
            },
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Worker",
                ProjectLink = "https://octopus.example.com/app#/Spaces-1/projects/worker",
                Version = "2.0.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-102",
                Deployments =
                [
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "Staging",
                        Link = "https://octopus.example.com/app#/Spaces-1/projects/worker/deployments/releases/2.0.0/deployments/Deployments-301",
                        State = OctopusDeploymentState.Completed,
                    },
                    new OctopusEnvironmentDeployment
                    {
                        EnvironmentName = "Production",
                        Link = "https://octopus.example.com/app#/Spaces-1/releases/Releases-102",
                        State = OctopusDeploymentState.Pending,
                    },
                ],
            },
            new OctopusReleaseSummary
            {
                Space = "Default",
                ProjectName = "Database",
                ProjectLink = "https://octopus.example.com/app#/Spaces-1/projects/database",
                Version = "3.0.0",
                ReleaseLink = "https://octopus.example.com/app#/Spaces-1/releases/Releases-103",
            },
        };

        return Verify(releases.ToMarkdown("Octopus Releases"), "md");
    }
}
