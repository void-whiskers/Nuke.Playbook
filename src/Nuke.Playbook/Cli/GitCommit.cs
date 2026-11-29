namespace Nuke.Playbook.Cli;

/// <summary>A commit's id and subject line.</summary>
public sealed record GitCommit(string Id, string Subject);
