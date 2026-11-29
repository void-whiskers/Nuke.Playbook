using Nuke.Common.IO;
using Tommy;

namespace Nuke.Playbook.Meta;

public static class MetaFileExtensions
{
    public static IEnumerable<ParsedMetaFile> WithAllTables(
        this IEnumerable<ParsedMetaFile> metaFiles,
        params string[] tables
    )
    {
        return metaFiles.Where(f => f.HasAllTables(tables));
    }

    public static bool HasAllTables(
        this ParsedMetaFile metaFile,
        params string[] tables
    )
    {
        return tables.All(t => metaFile.Data.Keys.Contains(t, StringComparer.Ordinal));
    }

    public static bool HasTable(
        this ParsedMetaFile metaFile,
        string table
    )
    {
        ArgumentNullException.ThrowIfNull(metaFile);
        return metaFile.Data.Keys.Contains(table, StringComparer.Ordinal);
    }

    public static IEnumerable<ParsedMetaFile> WithTable(
        this IEnumerable<ParsedMetaFile> metaFiles,
        string table
    )
    {
        return metaFiles.Where(f => f.HasTable(table));
    }

    public static T? GetEnum<T>(this TomlNode node, string key)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(node);
        var t = typeof(T);

        if (!t.IsEnum)
            throw new InvalidOperationException("typeof(T) must be an enum");

        return node.HasKey(key) && Enum.TryParse(t, node[key].AsString, true, out var contentsValue)
            ? (T?)contentsValue
            : null;
    }

    public static (T? enumeration, string? customValue) GetEnumOrCustomString<T>(
        this TomlNode node,
        string key
    )
        where T : struct
    {
        var enumValue = node.GetEnum<T>(key);

        if (enumValue.HasValue)
        {
            return (enumValue.Value, null);
        }

        return (null, node.GetString(key));
    }

    public static T GetEnumOrDefault<T>(this TomlNode node, string key, T defaultValue)
        where T : struct
    {
        return node.GetEnum<T>(key) ?? defaultValue;
    }

    public static string? GetString(this TomlNode node, string key)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.HasKey(key) ? node[key].AsString.ToString() : null;
    }

    public static int? GetInt(this TomlNode node, string key)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.HasKey(key) ? node[key].AsInteger : (int?)null;
    }

    public static int GetInt(this TomlNode node, string key, int defaultValue)
    {
        return node.GetInt(key) ?? defaultValue;
    }

    public static bool? GetBool(this TomlNode node, string key)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.HasKey(key) ? node[key].AsBoolean : (bool?)null;
    }

    public static bool GetBool(this TomlNode node, string key, bool defaultValue)
    {
        return node.GetBool(key) ?? defaultValue;
    }

    public static string GetString(this TomlNode node, string key, string defaultValue)
    {
        return node.GetString(key) ?? defaultValue;
    }

    public static IReadOnlyCollection<string>? GetStringList(this TomlNode node, string key)
    {
        ArgumentNullException.ThrowIfNull(node);
        var array = node.HasKey(key) ? node[key].AsArray : null;
        if (array == null)
        {
            return null;
        }

        var items = array.OfType<TomlString>().ToArray();

        if (items.Length == 0)
        {
            return null;
        }

        return items.Select(ts => ts.ToString()).ToList();
    }

    public static IReadOnlyCollection<string> GetStringList(this TomlNode node, string key, IReadOnlyCollection<string> defaultValue)
    {
        return node.GetStringList(key) ?? defaultValue;
    }


    public static IReadOnlyCollection<T> GetCollection<T>(
        this TomlNode node,
        string key,
        Func<TomlNode, T?> mapping
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.HasKey(key)
            ? node[key]
                .AsArray.Cast<TomlNode>()
                .Select(mapping)
                .Where(m => m != null)
                .Cast<T>()
                .ToList()
            : [];
    }

    public static IReadOnlyCollection<T> GetCollection<T>(
        this TomlNode node,
        string singleKey,
        string arrayKey,
        Func<TomlNode, T> mapping
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(mapping);
        var results = new List<T>();

        if (node.HasKey(singleKey))
        {
            results.Add(mapping(node[singleKey]));
        }

        if (node.HasKey(arrayKey))
        {
            results.AddRange(node[arrayKey].AsArray.Cast<TomlNode>().Select(mapping));
        }

        return results;
    }

    public static IReadOnlyCollection<T> GetCollectionBeginningWith<T>(
        this TomlNode node,
        string keyPrefix,
        AbsolutePath jobFolder,
        Func<AbsolutePath, string, TomlNode, T> mapping
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        return node
            .Keys.Where(k => k.StartsWith(keyPrefix, StringComparison.InvariantCultureIgnoreCase))
            .Select(key => mapping(jobFolder, key, node[key]))
            .ToList();
    }

    public static T? Get<T>(this TomlNode? node, string key, Func<TomlNode, T?> mapping)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (node?.TryGetNode(key, out var nodeValue) == true)
        {
            return mapping(nodeValue);
        }

        return null;
    }

    public static T? Get<T>(this TomlNode? node, string key, Func<TomlNode, T?> mapping)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (node?.TryGetNode(key, out var nodeValue) == true)
        {
            return mapping(nodeValue);
        }

        return null;
    }
}
