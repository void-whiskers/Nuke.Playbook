using System;
using System.Collections.Generic;
using System.Linq;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Makes one operation of a fake fail, once, as if the service had been unavailable for that call: the build that makes it fails, and the next one finds the
/// operation working. An operation is named by what it is ("git push origin/main:refs/heads/release-1.2.0", "github publish release 1.1.0"), and a name matches
/// the operations that start with it.
/// </summary>
public sealed class FaultPlan
{
    private readonly List<(string Prefix, Exception? Error)> _armed = [];
    private readonly List<string> _tripped = [];

    /// <summary>The operations that failed, in order.</summary>
    public IReadOnlyList<string> Tripped => this._tripped;

    /// <summary>The operation fails with <paramref name="error"/>, or with an exception that is not a transient one when there is none.</summary>
    public void FailOnce(string operationPrefix, Exception? error = null) => this._armed.Add((operationPrefix, error));

    /// <summary>Called by a fake as it starts an operation; throws when that operation is armed, and disarms it.</summary>
    public void Trip(string operation)
    {
        var armed = this._armed.FirstOrDefault(a => operation.StartsWith(a.Prefix, StringComparison.Ordinal));
        if (armed == default)
        {
            return;
        }

        this._armed.Remove(armed);
        this._tripped.Add(operation);
        FakeLog.Did("fault", $"{operation} FAILED (injected)");
        throw armed.Error ?? new InvalidOperationException($"Injected failure: {operation}");
    }
}
