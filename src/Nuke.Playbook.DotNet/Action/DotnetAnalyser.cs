namespace Nuke.Playbook.DotNet.Action;

/// <summary>
/// An analyser or source generator packed with dotnet pack. Everything about it being an analyser (IncludeBuildOutput, BuildOutputTargetFolder) is set in the
/// project file, so this is a <see cref="DotnetPack"/> that is also known as one: another project in the repository may reference it by project, as an
/// analyser, which the formatter can only load once it has been built.
/// </summary>
public class DotnetAnalyser : DotnetPack
{
    public override string Type { get; } = nameof(DotnetAnalyser);
    public override string FriendlyType { get; } = "Dotnet Analyser";
    public override string Emoji { get; } = "🔍";
}
