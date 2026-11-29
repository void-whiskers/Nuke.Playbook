using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Nuke.Playbook.Generators;

/// <summary>
/// For every class deriving from Nuke.Playbook.Playbook, finds each IPlaybookPlugin&lt;T&gt; it picks up
/// (directly or through other interfaces) and overrides Playbook.PluginRegistrations to return those
/// plugins (the plugin type and its Register method), ordered so a plugin always registers after any plugin it inherits.
/// Generated code lives on the concrete class, so each call is an explicit cast to one closed
/// IPlaybookPlugin&lt;T&gt; - which is what keeps two plugin interfaces on one build from clashing the way a
/// shared default-interface method would (CS8705).
/// </summary>
[Generator]
public sealed class PluginRegistrationGenerator : IIncrementalGenerator
{
    internal const string PlaybookMetadataName = "Nuke.Playbook.Playbook";
    internal const string PluginInterfaceMetadataName = "Nuke.Playbook.Extension.IPlaybookPlugin`1";

    internal static readonly DiagnosticDescriptor BuildMustBePartial = new(
        "NPB001",
        "Build definition must be partial",
        "'{0}' picks up Playbook plugins ({1}) but isn't declared partial, so their registration can't be generated - add the 'partial' modifier to it and any types it is nested in",
        "Nuke.Playbook",
        DiagnosticSeverity.Error,
        true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var builds = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
                static (ctx, ct) => Analyse(ctx, ct))
            .Where(static model => model is not null);

        context.RegisterSourceOutput(builds, static (spc, model) => Emit(spc, model!)); // the Where above drops the null models
    }

    private static BuildModel? Analyse(GeneratorSyntaxContext ctx, CancellationToken ct)
    {
        var declaration = (ClassDeclarationSyntax)ctx.Node;
        if (ctx.SemanticModel.GetDeclaredSymbol(declaration, ct) is not { } symbol || !InheritsPlaybook(symbol))
        {
            return null;
        }

        // a class split over several partial declarations is visited once per declaration that lists
        // base types - only the first of those emits.
        var firstWithBases = symbol.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(ct))
            .OfType<ClassDeclarationSyntax>()
            .First(d => d.BaseList is not null);
        if (firstWithBases != declaration)
        {
            return null;
        }

        var pluginDefinition = ctx.SemanticModel.Compilation.GetTypeByMetadataName(PluginInterfaceMetadataName);
        if (pluginDefinition is null)
        {
            return null;
        }

        var plugins = PluginsOf(symbol, pluginDefinition);

        // nothing new over what the base build already registers, so nothing to override
        if (plugins.Count == 0 || (symbol.BaseType is { } baseType && PluginsOf(baseType, pluginDefinition).Count == plugins.Count))
        {
            return null;
        }

        var ordered = Order(plugins).Select(p => p.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).ToList();
        var hintName = Sanitise(symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) + ".PluginRegistrations.g.cs";

        if (!IsFullyPartial(symbol, ct))
        {
            var location = declaration.Identifier.GetLocation();
            return new BuildModel(hintName, null, new DiagnosticModel(
                symbol.Name,
                string.Join(", ", plugins.Select(p => p.Name)),
                location.SourceTree?.FilePath ?? string.Empty,
                location.SourceSpan,
                location.GetLineSpan().Span));
        }

        return new BuildModel(hintName, Render(symbol, ordered, ct), null);
    }

    private static bool InheritsPlaybook(INamedTypeSymbol symbol)
    {
        for (var type = symbol.BaseType; type is not null; type = type.BaseType)
        {
            if (type.Name == "Playbook" && type.ContainingNamespace.ToDisplayString() == "Nuke.Playbook")
            {
                return true;
            }
        }

        return false;
    }

    private static List<INamedTypeSymbol> PluginsOf(INamedTypeSymbol type, INamedTypeSymbol pluginDefinition) =>
        type.AllInterfaces
            .Where(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, pluginDefinition))
            .Select(i => i.TypeArguments[0])
            .OfType<INamedTypeSymbol>()
            .ToList();

    /// <summary>
    /// A plugin registers after every other plugin it inherits (a topological order over interface
    /// inheritance). Ties between unrelated plugins break by name so the output is stable.
    /// </summary>
    internal static List<INamedTypeSymbol> Order(List<INamedTypeSymbol> plugins)
    {
        var remaining = plugins.OrderBy(p => p.ToDisplayString(), StringComparer.Ordinal).ToList();
        var ordered = new List<INamedTypeSymbol>(remaining.Count);

        while (remaining.Count > 0)
        {
            // C# forbids cyclic interface inheritance, so there is always a plugin nothing else in
            // the remaining set has to come before.
            var next = remaining.First(candidate => !remaining.Any(other =>
                !SymbolEqualityComparer.Default.Equals(other, candidate) &&
                candidate.AllInterfaces.Contains(other, SymbolEqualityComparer.Default)));
            ordered.Add(next);
            remaining.Remove(next);
        }

        return ordered;
    }

    private static bool IsFullyPartial(INamedTypeSymbol symbol, CancellationToken ct)
    {
        for (var type = symbol; type is not null; type = type.ContainingType)
        {
            var declarations = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).OfType<TypeDeclarationSyntax>();
            if (!declarations.All(d => d.Modifiers.Any(SyntaxKind.PartialKeyword)))
            {
                return false;
            }
        }

        return true;
    }

    private static string Render(INamedTypeSymbol symbol, List<string> orderedPlugins, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");

        var types = new List<INamedTypeSymbol>();
        for (var type = symbol; type is not null; type = type.ContainingType)
        {
            types.Insert(0, type);
        }

        var hasNamespace = !symbol.ContainingNamespace.IsGlobalNamespace;
        if (hasNamespace)
        {
            sb.Append("namespace ").AppendLine(symbol.ContainingNamespace.ToDisplayString());
            sb.AppendLine("{");
        }

        foreach (var type in types)
        {
            sb.Append("partial ").Append(Keyword(type, ct)).Append(' ').Append(type.Name);
            if (type.TypeParameters.Length > 0)
            {
                sb.Append('<').Append(string.Join(", ", type.TypeParameters.Select(p => p.Name))).Append('>');
            }

            sb.AppendLine();
            sb.AppendLine("{");
        }

        const string Registration = "global::Nuke.Playbook.Extension.PluginRegistration";
        sb.AppendLine($"protected override global::System.Collections.Generic.IReadOnlyList<{Registration}> PluginRegistrations =>");
        sb.AppendLine($"new {Registration}[]");
        sb.AppendLine("{");
        foreach (var plugin in orderedPlugins)
        {
            sb.AppendLine($"new {Registration}(typeof({plugin}), ((global::Nuke.Playbook.Extension.IPlaybookPlugin<{plugin}>)this).Register),");
        }

        sb.AppendLine("};");

        foreach (var _ in types)
        {
            sb.AppendLine("}");
        }

        if (hasNamespace)
        {
            sb.AppendLine("}");
        }

        return sb.ToString();
    }

    private static string Keyword(INamedTypeSymbol type, CancellationToken ct) =>
        type.DeclaringSyntaxReferences[0].GetSyntax(ct) switch
        {
            RecordDeclarationSyntax { ClassOrStructKeyword.Text: { Length: > 0 } kind } => "record " + kind,
            RecordDeclarationSyntax => "record",
            TypeDeclarationSyntax declaration => declaration.Keyword.Text,
            _ => "class",
        };

    private static string Sanitise(string name) =>
        new(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

    private static void Emit(SourceProductionContext spc, BuildModel model)
    {
        if (model.Diagnostic is { } d)
        {
            spc.ReportDiagnostic(Diagnostic.Create(BuildMustBePartial,
                Location.Create(d.FilePath, d.Span, d.LineSpan), d.TypeName, d.Plugins));
        }

        if (model.Source is not null)
        {
            spc.AddSource(model.HintName, SourceText.From(model.Source, Encoding.UTF8));
        }
    }

    // plain strings/structs only, so the incremental pipeline can cache by value equality and never
    // holds a symbol alive between compilations.
    internal sealed record BuildModel(string HintName, string? Source, DiagnosticModel? Diagnostic);

    internal sealed record DiagnosticModel(string TypeName, string Plugins, string FilePath, TextSpan Span, LinePositionSpan LineSpan);
}
