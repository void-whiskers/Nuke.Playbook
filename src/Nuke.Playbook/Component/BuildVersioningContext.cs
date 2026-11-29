using System.Collections.Immutable;
using Nuke.Common.IO;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Component;

public class BuildVersioningContext
{
    private readonly IReadOnlyCollection<VersionedBuildItem> _baseVersions;
    private readonly ISet<VersionedBuildItem> _changes;
    private readonly IReadOnlySet<AbsolutePath> _fileChanges;

    public BuildVersioningContext(ISet<VersionedBuildItem> changes, IReadOnlyCollection<VersionedBuildItem> baseVersions, IReadOnlySet<AbsolutePath> fileChanges)
    {
        this._changes = changes;
        this._baseVersions = baseVersions;
        this._fileChanges = fileChanges;
    }

    public IReadOnlyCollection<VersionedBuildItem> Changes => this._changes.ToImmutableArray();
    public IReadOnlyCollection<VersionedBuildItem> BaseVersions => this._baseVersions.ToImmutableArray();

    public IReadOnlyCollection<AbsolutePath> ChangedFiles => this._fileChanges.ToImmutableArray();

    public bool MarkVersioned(VersionedBuildItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.HasAction<IUnversioned>())
        {
            return false;
        }

        return this._changes.Add(item);
    }
}
