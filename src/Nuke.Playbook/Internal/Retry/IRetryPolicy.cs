namespace Nuke.Playbook.Internal.Retry;

/// <summary>
/// Runs a step again when it fails for a reason that is likely to pass: GitHub or the network being briefly unavailable. Only steps that are safe to repeat go
/// through it, which is every step of the release, as each one checks what it is about to change.
/// </summary>
internal interface IRetryPolicy
{
    Task RunAsync(string description, Func<Task> step);

    Task<T> RunAsync<T>(string description, Func<Task<T>> step);
}
