// netstandard2.0 has no IsExternalInit, which record types need for their init-only members.
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit
{ }
