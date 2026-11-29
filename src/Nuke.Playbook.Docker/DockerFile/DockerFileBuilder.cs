using Nuke.Playbook.Docker.Actions;

namespace Nuke.Playbook.Docker.DockerFile;

internal sealed class DockerFileBuilder : IDockerFileBuilder
{
    private readonly DockerImage _action;
    private readonly List<string> _baseBuildArgs = new();
    private readonly List<string> _baseLabels = new();

    private readonly List<string> _baseTags = new();
    private readonly IDockerSettingsProvider _settingsProvider;

    internal DockerFileBuilder(DockerImage action, IDockerSettingsProvider settingsProvider)
    {
        this._action = action;
        this._settingsProvider = settingsProvider;
    }

    IDockerFileBuilder IDockerFileBuilder.WithLabel(params string[] labels)
    {
        this._baseLabels.AddRange(labels);
        return this;
    }

    IDockerFileBuilder IDockerFileBuilder.WithLabels(IEnumerable<string> labels)
    {
        this._baseLabels.AddRange(labels);
        return this;
    }

    IDockerFileBuilder IDockerFileBuilder.WithTag(params string[] tags)
    {
        this._baseTags.AddRange(tags);
        return this;
    }

    IDockerFileBuilder IDockerFileBuilder.WithTags(IEnumerable<string> tags)
    {
        this._baseTags.AddRange(tags);
        return this;
    }

    IDockerFileBuilder IDockerFileBuilder.WithBuildArg(params string[] buildArgs)
    {
        this._baseBuildArgs.AddRange(buildArgs);
        return this;
    }

    IDockerFileBuilder IDockerFileBuilder.WithBuildArgs(IEnumerable<string> buildArgs)
    {
        this._baseBuildArgs.AddRange(buildArgs);
        return this;
    }

    /// <summary>
    /// What a candidate is pushed under: the version and the build time tags. The tags a package lists in its meta
    /// file belong to a release, so they are only added when it is promoted - see <see cref="GetPromotionTags"/>.
    /// </summary>
    public IReadOnlyCollection<string> GetTags() => this.Qualified(this._baseTags.Concat(this._settingsProvider.Settings.BuildTimeTags));

    /// <summary>
    /// What a release is tagged with when a candidate is promoted: everything a build is tagged with, the tags the package lists in
    /// its meta file and <c>latest</c>.
    /// </summary>
    public IReadOnlyCollection<string> GetPromotionTags() => this.Qualified(
        this._baseTags
            .Concat(this._action.Tags)
            .Concat(this._settingsProvider.Settings.BuildTimeTags)
            .Append("latest"));

    private string[] Qualified(IEnumerable<string> tags) => tags
        .Distinct(StringComparer.Ordinal)
        .Select(tag => $"{this._action.FullyQualifiedName}:{tag}")
        .ToArray();

    public IReadOnlyCollection<string> GetLabels() => this._action.Labels.Concat(this._baseLabels).ToArray();
    public IReadOnlyCollection<string> GetBuildArgs() => this._action.BuildArgs.Concat(this._baseBuildArgs).ToArray();
}
