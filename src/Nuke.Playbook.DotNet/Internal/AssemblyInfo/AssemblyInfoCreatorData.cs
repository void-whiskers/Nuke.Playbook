using System.Globalization;

namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal abstract class AssemblyInfoCreatorData
{
    private readonly Dictionary<string, string> _customAttributes;
    private readonly Dictionary<string, string> _dictionary;
    private readonly string _falseStringValue;
    private readonly HashSet<string> _internalVisibleTo;
    private readonly Dictionary<string, string> _metadataAttributes;
    private readonly HashSet<string> _namespaces;
    private readonly string _trueStringValue;

    protected AssemblyInfoCreatorData(AssemblyInfoSettings settings, bool isVisualBasicAssemblyInfoFile)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this._dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        this._customAttributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        this._metadataAttributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        this._namespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        this._internalVisibleTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        this._falseStringValue = isVisualBasicAssemblyInfoFile ? "False" : "false";
        this._trueStringValue = isVisualBasicAssemblyInfoFile ? "True" : "true";

        // Add attributes.
        this.AddAttribute("AssemblyTitle", "System.Reflection", settings.Title);
        this.AddAttribute("AssemblyDescription", "System.Reflection", settings.Description);
        this.AddAttribute("AssemblyCompany", "System.Reflection", settings.Company);
        this.AddAttribute("AssemblyProduct", "System.Reflection", settings.Product);
        this.AddAttribute("AssemblyVersion", "System.Reflection", settings.Version);
        this.AddAttribute("AssemblyFileVersion", "System.Reflection", settings.FileVersion);
        this.AddAttribute("AssemblyInformationalVersion", "System.Reflection", settings.InformationalVersion);
        this.AddAttribute("AssemblyCopyright", "System.Reflection", settings.Copyright);
        this.AddAttribute("AssemblyTrademark", "System.Reflection", settings.Trademark);
        this.AddAttribute("AssemblyConfiguration", "System.Reflection", settings.Configuration);
        this.AddAttribute("Guid", "System.Runtime.InteropServices", settings.Identifier);
        this.AddAttribute("ComVisible", "System.Runtime.InteropServices", settings.ComVisible);
        this.AddAttribute("CLSCompliant", "System", settings.ClsCompliant);

        // Add assemblies that internals are visible to.
        if (settings.InternalsVisibleTo != null)
        {
            foreach (var item in settings.InternalsVisibleTo)
            {
                this._internalVisibleTo.Add(string.Concat("InternalsVisibleTo(\"", item.UnQuote(), "\")"));
            }

            if (this._internalVisibleTo.Count > 0)
            {
                this._namespaces.Add("System.Runtime.CompilerServices");
            }
        }

        if (settings.CustomAttributes != null)
        {
            foreach (var item in settings.CustomAttributes)
            {
                this.AddCustomAttribute(item.Name, item.NameSpace, item.Value, item.UseRawValue);
            }
        }

        if (settings.MetaDataAttributes != null)
        {
            foreach (var item in settings.MetaDataAttributes)
            {
                this.AddMetadataAttribute(item.NameSpace, item.Key, item.Value);
            }
        }
    }

    public abstract string AttributeFormat { get; }
    public abstract string AttributeWithValueFormat { get; }
    public abstract string AttributeWithKeyValueFormat { get; }
    public abstract string Comment { get; }
    public abstract string UsingFormat { get; }

    public IDictionary<string, string> Attributes => this._dictionary;

    public IDictionary<string, string> CustomAttributes => this._customAttributes;

    public IDictionary<string, string> MetadataAttributes => this._metadataAttributes;

    public ISet<string> Namespaces => this._namespaces;

    public ISet<string> InternalVisibleTo => this._internalVisibleTo;

    private void AddAttribute(string name, string @namespace, bool? value)
    {
        if (value != null)
        {
            this.AddAttributeCore(this.Attributes, name, @namespace, value.Value ? this._trueStringValue : this._falseStringValue);
        }
    }

    private void AddAttribute(string name, string @namespace, string? value)
    {
        if (value != null)
        {
            this.AddAttributeCore(this.Attributes, name, @namespace, string.Concat("\"", value, "\""));
        }
    }

    private void AddCustomAttribute(string name, string @namespace, object value, bool isRawValue)
    {
        var attributeValue = this.AttributeValueToString(value, isRawValue);

        this.AddAttributeCore(this.CustomAttributes, name, @namespace, attributeValue);
    }

    private string AttributeValueToString(object value, bool isRawValue)
    {
        switch (value)
        {
            case null:
                {
                    return string.Empty;
                }
            case bool boolValue:
                {
                    return boolValue ? this._trueStringValue : this._falseStringValue;
                }
            case string stringValue:
                {
                    return string.IsNullOrWhiteSpace(stringValue)
                        ? string.Empty
                        : isRawValue
                            ? stringValue
                            : string.Concat("\"", stringValue.Replace("\"", "\\\"", StringComparison.Ordinal), "\"");
                }
            default:
                {
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                }
        }
    }

    private void AddMetadataAttribute(string @namespace, string? key, string? value)
    {
        if (key != null && value != null)
        {
            this.AddAttributeCore(this.MetadataAttributes, string.Concat("\"", key, "\""), @namespace,
                string.Concat("\"", value, "\""));
        }
    }

    private void AddAttributeCore(IDictionary<string, string> dict, string name, string @namespace, string value)
    {
        dict[name] = value;
        this.Namespaces.Add(@namespace);
    }
}
