using System.Text.Json.Nodes;
using Nuke.Playbook.Exceptions;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Sbom;

/// <summary>Changes made to a CycloneDX document after it was made.</summary>
public static class SbomDocument
{
    /// <summary>
    /// A package is promoted by changing its candidate version to its release version without rebuilding it, so the bill of materials inside it is changed the
    /// same way: every reference to a package that is promoted (<c>pkg:nuget/Id@candidate</c>, in the component's own reference and purl, in the dependency
    /// graph and in the component list) names the release version, and so does the <c>version</c> beside each such name.
    /// </summary>
    public static string Promote(string json, IReadOnlyDictionary<string, (Version Rc, Version Release)> promotionsByPackageId)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(promotionsByPackageId);

        var document = JsonNode.Parse(json) ?? throw new BuildConfigurationException("The software bill of materials is empty");
        Visit(document, promotionsByPackageId);
        return document.ToJsonString(_indented);
    }

    /// <summary>
    /// Makes a document the way the viewers and parsers in common use read it. The tools that make bills of materials write <c>metadata.tools</c> as an object
    /// (<c>{ "components": [...] }</c>, the form from CycloneDX 1.5), and some of them write the whole document on one line; both are valid, and neither is
    /// read by every viewer. The tools are written as the list of <c>vendor</c>, <c>name</c> and <c>version</c> that every version of the format accepts, and
    /// the document is indented.
    /// </summary>
    public static string Normalise(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var document = JsonNode.Parse(json) ?? throw new BuildConfigurationException("The software bill of materials is empty");
        if (document["metadata"] is JsonObject metadata && metadata["tools"] is JsonObject tools)
        {
            var legacy = new JsonArray();
            foreach (var tool in tools["components"]?.AsArray().OfType<JsonObject>() ?? [])
            {
                legacy.Add(LegacyTool(tool));
            }

            metadata["tools"] = legacy;
        }

        return document.ToJsonString(_indented);
    }

    private static readonly System.Text.Json.JsonSerializerOptions _indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static JsonObject LegacyTool(JsonObject tool)
    {
        var legacy = new JsonObject();
        var vendor = tool["author"]?.GetValue<string>()
                     ?? tool["authors"]?.AsArray().FirstOrDefault()?["name"]?.GetValue<string>()
                     ?? tool["group"]?.GetValue<string>()
                     ?? tool["publisher"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(vendor))
        {
            legacy["vendor"] = vendor;
        }

        foreach (var key in new[] { "name", "version", "externalReferences" })
        {
            if (tool[key] is { } value)
            {
                legacy[key] = value.DeepClone();
            }
        }

        return legacy;
    }

    private static void Visit(JsonNode? node, IReadOnlyDictionary<string, (Version Rc, Version Release)> promotions)
    {
        switch (node)
        {
            case JsonObject obj:
                PromoteNamedComponent(obj, promotions);
                foreach (var property in obj.ToArray())
                {
                    if (property.Value is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        obj[property.Key] = PromoteReferences(text, promotions);
                    }
                    else
                    {
                        Visit(property.Value, promotions);
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        array[i] = PromoteReferences(text, promotions);
                    }
                    else
                    {
                        Visit(array[i], promotions);
                    }
                }

                break;
        }
    }

    // a component with the name of a promoted package, at its candidate version
    private static void PromoteNamedComponent(JsonObject obj, IReadOnlyDictionary<string, (Version Rc, Version Release)> promotions)
    {
        if (obj["name"]?.GetValue<string>() is { } name
            && obj["version"]?.GetValue<string>() is { } version
            && promotions.TryGetValue(name, out var promoted)
            && string.Equals(version, promoted.Rc.ToString(), StringComparison.Ordinal))
        {
            obj["version"] = promoted.Release.ToString();
        }
    }

    private static string PromoteReferences(string text, IReadOnlyDictionary<string, (Version Rc, Version Release)> promotions)
    {
        foreach (var (id, promoted) in promotions)
        {
            text = text.Replace($"pkg:nuget/{id}@{promoted.Rc}", $"pkg:nuget/{id}@{promoted.Release}", StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }
}
