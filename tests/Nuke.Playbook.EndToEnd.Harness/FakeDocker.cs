using System;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// Whether a build in a test finds docker on its machine. The real check runs the docker CLI, which would make a test depend on the machine it runs on.
/// A test says it with the <c>FakeDockerAvailable</c> parameter. Without one, a build server has docker (it is a requirement there) and a developer's
/// machine has it only for a build that asked for it with <c>LocalDockerPush</c>, so a test that says nothing about docker does not have docker switched
/// on by being run on a machine that has it.
/// </summary>
internal static class FakeDocker
{
    public static bool IsAvailable(bool serverBuild)
    {
        var said = Environment.GetEnvironmentVariable("NUKE_FAKEDOCKERAVAILABLE");
        if (said != null)
        {
            return string.Equals(said, "true", StringComparison.OrdinalIgnoreCase);
        }

        return serverBuild || string.Equals(Environment.GetEnvironmentVariable("NUKE_LOCALDOCKERPUSH"), "true", StringComparison.OrdinalIgnoreCase);
    }
}
