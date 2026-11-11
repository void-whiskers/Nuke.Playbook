namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal sealed class AssemblyInfoParseResult
{
    private readonly List<string> _internalsVisibleTo;

    public AssemblyInfoParseResult(string? clsCompliant,
        string? company,
        string? comVisible,
        string? configuration,
        string? copyright,
        string? description,
        string? assemblyFileVersion,
        string? identifier,
        string? assemblyInformationalVersion,
        string? product,
        string? title,
        string? trademark,
        string? assemblyVersion,
        IEnumerable<string>? internalsVisibleTo)
    {
        this.ClsCompliant = !string.IsNullOrWhiteSpace(clsCompliant) && bool.Parse(clsCompliant);
        this.Company = company ?? string.Empty;
        this.ComVisible = !string.IsNullOrWhiteSpace(comVisible) && bool.Parse(comVisible);
        this.Configuration = configuration ?? string.Empty;
        this.Copyright = copyright ?? string.Empty;
        this.Description = description ?? string.Empty;
        this.AssemblyFileVersion = assemblyFileVersion ?? string.Empty;
        this.Identifier = identifier ?? string.Empty;
        this.AssemblyInformationalVersion = assemblyInformationalVersion ?? string.Empty;
        this.Product = product ?? string.Empty;
        this.Title = title ?? string.Empty;
        this.Trademark = trademark ?? string.Empty;
        this.AssemblyVersion = assemblyVersion ?? string.Empty;
        this._internalsVisibleTo = new List<string>(internalsVisibleTo ?? []);
    }

    public bool ClsCompliant { get; }
    public string Company { get; }
    public bool ComVisible { get; }
    public string Configuration { get; }
    public string Copyright { get; }
    public string Description { get; }
    public string AssemblyFileVersion { get; }

    public string Identifier { get; }
    public string AssemblyInformationalVersion { get; }
    public string Product { get; }
    public string Title { get; }
    public string Trademark { get; }
    public string AssemblyVersion { get; }
    public ICollection<string> InternalsVisibleTo => this._internalsVisibleTo;
}
