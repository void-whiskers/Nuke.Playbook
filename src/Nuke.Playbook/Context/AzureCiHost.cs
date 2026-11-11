namespace Nuke.Playbook.Context;

internal sealed record AzureCiHost(long? PullRequestId, string? PullRequestSourceBranch, string? PullRequestTargetBranch, long BuildId) : CiHost;
