using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Serilog;

namespace Nuke.Playbook.Docker.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class LocalBaseImageResolver : ILocalBaseImageResolver
{
    private readonly IBuildContext _buildContext;
    private readonly Dictionary<string, string> _cache = [];

    public LocalBaseImageResolver(IBuildContext buildContext)
    {
        this._buildContext = buildContext;
    }

    public string? Resolve(string? actionLocalBase)
    {
        if (string.IsNullOrWhiteSpace(actionLocalBase))
        {
            return null;
        }

        if (this._cache.TryGetValue(actionLocalBase, out var cached))
        {
            Log.Debug("Found cached {localBase} with tag {tag}", actionLocalBase, cached);
            return cached;
        }

        Log.Debug("Looking for local base image: {localBase}", actionLocalBase);
        var baseImage = this._buildContext.BuildItems.WithAction<BaseImage>()
            .WhereAction(i => string.Equals(i.NativeName, actionLocalBase, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(i => i.Actions.Count != 0);

        if (baseImage == null)
        {
            return null;
        }

        Log.Debug("Found local base image: {localBase}", baseImage.Name);
        var baseArtifact = baseImage.Actions.First();
        var localBase = $"{baseArtifact.FullyQualifiedName}:{baseImage.Version.VersionAtBuildTime}";
        this._cache[actionLocalBase] = localBase;
        return localBase;
    }
}
