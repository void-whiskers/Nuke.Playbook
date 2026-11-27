using Serilog;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// A fake that stands in for real work says so in the build log, so a run that passes shows the work it expected was done, by a fake. The line has a fixed
/// prefix, <c>[fake tool]</c>, so a test (or a person reading the log) can find them. Names, versions and paths go in; tokens and keys never do.
/// </summary>
public static class FakeLog
{
    public static void Did(string tool, string what) => Log.Information("[fake {Tool}] {What}", tool, what);
}
