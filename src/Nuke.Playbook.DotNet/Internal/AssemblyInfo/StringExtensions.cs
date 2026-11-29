namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal static class StringExtensions
{
    public static string Quote(this string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsQuoted(value))
        {
            value = string.Concat("\"", value, "\"");
        }

        return value;
    }

    public static string UnQuote(this string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (IsQuoted(value))
        {
            value = value.Trim('"');
        }

        return value;
    }

    private static bool IsQuoted(this string value)
    {
        return value.StartsWith('"')
               && value.EndsWith('"');
    }
}
