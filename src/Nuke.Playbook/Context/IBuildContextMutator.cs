using System.Collections.Immutable;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Component;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Context;

/// <summary>
/// The read+write view of the build context. Extends IBuildContext (rather than being a standalone
/// write-only interface) so a service that needs to mutate state only has to resolve/inject one
/// thing to get both sides, instead of resolving IBuildContext and IBuildContextMutator separately.
/// Constructor signatures still make it visible which services are allowed to mutate build state:
/// read-only consumers take IBuildContext, read+write consumers take IBuildContextMutator.
/// </summary>
public interface IBuildContextMutator : IBuildContext
{
    void SetBuildVersion(VersionSet version, BuildType buildType);
    void SetPrInfo(PrInfo info);
    void SetChangeSummary(ChangeSummary summary);
    void SetReleaseNotes(ReleaseNotesSummary summary);
    void SetUnitTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries);
    void SetIntegrationTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries);
    void SetDatabaseVerificationSummaries(IReadOnlyCollection<DatabaseVerificationSummary> summaries);
    void SetOctopusReleaseSummaries(IReadOnlyCollection<OctopusReleaseSummary> summaries);
    void SetImageScans(IReadOnlyCollection<ImageScanSummary> scans);
    void SetSbomPackageVersion(string? version);
    void SetIntermediateBuildItems(ImmutableArray<BuildItem> buildItems);
    void SetBuildItemsCollection(ImmutableArray<VersionedBuildItem> buildItems);
}
