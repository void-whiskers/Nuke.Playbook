using System;
using System.Reflection;
using Xunit.Sdk;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// Put this on any test (or test class) that starts containers - the sql verification, anything using Testcontainers.
/// The test fails first, with a message saying docker is needed, when docker isn't available; it is never skipped.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class RequiresDockerAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest) => DockerAvailability.Require();
}
