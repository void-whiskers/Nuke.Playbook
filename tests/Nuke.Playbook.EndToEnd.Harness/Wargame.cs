using System.Threading;
using Nuke.Common;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// The test version of a <see cref="Playbook"/>: every build the end-to-end tests run derives from it. It lets the harness see the
/// build that is running, so the fake build environment can report the same success or failure a real one does (a failed
/// target makes the workflow's closing steps stop short of tagging and releasing), and it writes what the build does to the
/// test's output when it finishes: a table of the targets, their status and how long each took.
/// </summary>
internal abstract class Wargame : Playbook, INukeBuild
{
    private static Wargame? _current;
    protected bool isLocal;

    // The targets that only run "in CI" ask Nuke's own host, which is a terminal here, and would be skipped: a build that passes having done none
    // of its publishing. A wargame is a build server's run by default. If local is set these flags are flipped.
    protected bool isServer = true;

    protected Wargame(WarGameType type)
    {
        if (type == WarGameType.Local)
        {
            this.isLocal = true;
            this.isServer = false;
        }
        Volatile.Write(ref _current, this);
    }

    /// <summary>The build running now - only one runs at a time, the tests share a collection for that reason.</summary>
    public static Wargame? Current => Volatile.Read(ref _current);

    bool INukeBuild.IsServerBuild => this.isServer;
    bool INukeBuild.IsLocalBuild => this.isLocal;
}
