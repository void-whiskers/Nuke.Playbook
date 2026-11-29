using Nuke.Playbook.Changes;

namespace Nuke.Playbook.Tests.Changes;

public class ReleaseNotesExtensionsTests
{
    [Fact]
    public Task ToMarkdown_WithNoNotes_RendersNoIssuesLinkedMessage()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components = []
        };

        return Verify(summary.ToMarkdown(), "md");
    }

    [Fact]
    public Task ToMarkdown_WithChangedComponent_ListsItUnderChangedComponents()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion { Name = "Api", BaseVersion = "1.0.0", UpdatedVersion = "1.1.0" }
            ]
        };

        return Verify(summary.ToMarkdown(), "md");
    }

    [Fact]
    public Task ToMarkdown_WithUnchangedComponent_ListsItUnderUnchangedComponents()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion { Name = "Api", BaseVersion = "1.0.0" }
            ]
        };

        return Verify(summary.ToMarkdown(), "md");
    }

    [Fact]
    public Task ToMarkdown_ExcludesArtifactsByDefault()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion
                {
                    Name = "Api",
                    BaseVersion = "1.0.0",
                    Artifacts = [new ComponentArtifact { Name = "Artifact", Reference = "myimage:1.0.0", Type = "Docker", Emoji = "🐳" }]
                }
            ]
        };

        return Verify(summary.ToMarkdown(), "md");
    }

    [Fact]
    public Task ToMarkdown_WithMultipleArtifactsAndExcludingArtifacts_RendersBrSeparatedArtifactListInComponentCell()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion
                {
                    Name = "Worker",
                    BaseVersion = "2.0.0",
                    Artifacts =
                    [
                        new ComponentArtifact { Name = "Artifact", Reference = "myrepo/worker:2.0.0", Type = "Docker", Emoji = "🐳" },
                        new ComponentArtifact { Name = "Artifact", Reference = "MyCompany.Worker.Migrations", Type = "NuGet", Emoji = "📦" },
                    ]
                }
            ]
        };

        return Verify(summary.ToMarkdown(), "md");
    }

    [Fact]
    public Task ToMarkdown_IncludesArtifactsWhenRequested()
    {
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion
                {
                    Name = "Api",
                    BaseVersion = "1.0.0",
                    Artifacts = [new ComponentArtifact { Name = "Artifact", Reference = "myimage:1.0.0", Type = "Docker", Emoji = "🐳" }]
                }
            ]
        };

        return Verify(summary.ToMarkdown(includeArtifacts: true), "md");
    }

    [Fact]
    public Task ToMarkdown_WithFullyPopulatedSummary_RendersAllSections()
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
                    Notes = "Added the widget API\nFixed widget rendering on startup"
                },
                new ReleaseNote
                {
                    IssueId = "456",
                    IssueTitle = "Improve gadget performance",
                    IssueUrl = "https://github.com/example/repo/issues/456",
                    Notes = "Reduced gadget startup time by 50%"
                }
            ],
            Components =
            [
                new ComponentVersion
                {
                    Name = "Api",
                    BaseVersion = "1.0.0",
                    UpdatedVersion = "1.1.0",
                    Artifacts =
                    [
                        new ComponentArtifact { Name = "Artifact", Reference = "myrepo/api:1.1.0", Type = "Docker", Emoji = "🐳" },
                        new ComponentArtifact { Name = "Artifact", Reference = "MyCompany.Api", Type = "NuGet", Emoji = "📦" }
                    ]
                },
                new ComponentVersion
                {
                    Name = "Worker",
                    BaseVersion = "2.3.1",
                    Artifacts = [new ComponentArtifact { Name = "Artifact", Reference = "myrepo/worker:2.3.1", Type = "Docker", Emoji = "🐳" }]
                },
                new ComponentVersion
                {
                    Name = "Database",
                    BaseVersion = "5.0.0"
                }
            ]
        };

        return Verify(summary.ToMarkdown(includeArtifacts: true), "md");
    }

    [Fact]
    public Task ToMarkdown_GroupsComponentsByPrimaryArtifactType()
    {
        // deliberately scrambled input order - the point is that ToMarkdown does the sorting, not the caller
        var summary = new ReleaseNotesSummary
        {
            Notes = [],
            Components =
            [
                new ComponentVersion
                {
                    Name = "Zebra",
                    BaseVersion = "1.0.0",
                    Artifacts = [Artifact("MyCompany.Zebra", "NuGet", "📦")]
                },
                new ComponentVersion
                {
                    Name = "Api",
                    BaseVersion = "1.0.0",
                    UpdatedVersion = "1.1.0",
                    // multi-artifact: "Docker" is alphabetically first, so this groups with the other Docker
                    // components rather than the NuGet ones - "that might get fun" is exactly this case
                    Artifacts = [Artifact("myrepo/api:1.1.0", "Docker", "🐳"), Artifact("MyCompany.Api", "NuGet", "📦")]
                },
                new ComponentVersion
                {
                    Name = "NoArtifacts",
                    BaseVersion = "1.0.0",
                    UpdatedVersion = "1.1.0"
                },
                new ComponentVersion
                {
                    Name = "Analyzer",
                    BaseVersion = "1.0.0",
                    UpdatedVersion = "1.1.0",
                    Artifacts = [Artifact("MyCompany.Analyzer", "NuGet", "📦")]
                },
                new ComponentVersion
                {
                    Name = "Worker",
                    BaseVersion = "1.0.0",
                    UpdatedVersion = "1.1.0",
                    Artifacts = [Artifact("myrepo/worker:1.1.0", "Docker", "🐳")]
                },
                new ComponentVersion
                {
                    Name = "Database",
                    BaseVersion = "1.0.0"
                },
                new ComponentVersion
                {
                    Name = "Assembly",
                    BaseVersion = "1.0.0",
                    Artifacts = [Artifact("MyCompany.Assembly.dll", "Assembly", "🧩")]
                }
            ]
        };

        // expected: within each table, Docker-primary components first (name-sorted), then NuGet, then
        // no-artifact components last - i.e. changed: Api, Worker, Analyzer, NoArtifacts;
        // unchanged: Assembly, Zebra, Database
        return Verify(summary.ToMarkdown(includeArtifacts: true), "md");
    }

    private static ComponentArtifact Artifact(string reference, string type, string emoji) =>
        new() { Name = "Artifact", Reference = reference, Type = type, Emoji = emoji };
}
