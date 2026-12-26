using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Keeps an app from needing a lazy assembly before its components render (spec 5.11).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LazyAssemblyAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor OwnPropType = new(
        "CSX0309", "Prop type in a lazy assembly", "The [Lazy] component '{0}' has a prop of type '{1}', which is in the same project. Move the type to a project that loads at startup.",
        "Fibra", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UsesLazyType = new(
        "CSX0310", "Type in a lazy assembly", "'{0}' is in '{1}', which has [Lazy] components and loads on demand. Using it here would need the assembly at startup.",
        "Fibra", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [OwnPropType, UsesLazyType];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSymbolAction(CheckEntry, SymbolKind.NamedType);
        context.RegisterCompilationStartAction(start =>
        {
            if (!CanBeInApp(start.Compilation)) return;
            var lazy = new HashSet<IAssemblySymbol>(start.Compilation.SourceModule.ReferencedAssemblySymbols
                .Where(a => Has(a, "LazyAssemblyAttribute")), SymbolEqualityComparer.Default);
            if (lazy.Count > 0)
                start.RegisterSyntaxNodeAction(c => CheckName(c, lazy), SyntaxKind.IdentifierName, SyntaxKind.GenericName);
        });
    }

    /// <summary>
    /// Programs that don't run in a browser, such as test projects, load every assembly by themselves. Fibra.Sdk marks
    /// apps with the attribute.
    /// </summary>
    private static bool CanBeInApp(Compilation compilation) =>
        compilation.Options.OutputKind is OutputKind.DynamicallyLinkedLibrary or OutputKind.NetModule
        || compilation.Assembly.GetAttributes().Any(a => a.AttributeClass?.Name == "SupportedOSPlatformAttribute" && a.ConstructorArguments is [{ Value: "browser" }]);

    private static void CheckEntry(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.GetAttributes().FirstOrDefault(a => IsNamed(a, "LazyEntryAttribute")) is not { } entry) return;
        foreach (var parameter in type.GetMembers("Create").OfType<IMethodSymbol>().SelectMany(m => m.Parameters))
            if (FindOwnType(parameter.Type, type.ContainingAssembly) is { } own)
                context.ReportDiagnostic(Diagnostic.Create(OwnPropType, LocationOf(parameter), entry.ConstructorArguments[0].Value, own.Name));
    }

    /// <summary>Its type, because that comes from the .csxm file. The name in the entry is generated.</summary>
    private static Location LocationOf(IParameterSymbol parameter) =>
        (parameter.DeclaringSyntaxReferences[0].GetSyntax() as ParameterSyntax)?.Type?.GetLocation() ?? parameter.Locations[0];

    /// <summary>Looks into type arguments and arrays too, such as IReadOnlyList&lt;Row&gt;.</summary>
    private static ITypeSymbol? FindOwnType(ITypeSymbol type, IAssemblySymbol assembly) => type switch
    {
        IArrayTypeSymbol array => FindOwnType(array.ElementType, assembly),
        ITypeParameterSymbol => null,
        INamedTypeSymbol named when !SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, assembly) =>
            named.TypeArguments.Select(t => FindOwnType(t, assembly)).FirstOrDefault(t => t is not null),
        _ => type,
    };

    private static void CheckName(SyntaxNodeAnalysisContext context, HashSet<IAssemblySymbol> lazy)
    {
        if (context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol is not INamedTypeSymbol type) return;
        if (type.ContainingAssembly is not { } assembly || !lazy.Contains(assembly) || IsInProxy(context)) return;
        context.ReportDiagnostic(Diagnostic.Create(UsesLazyType, context.Node.GetLocation(), type.Name, assembly.Name));
    }

    private static bool IsInProxy(SyntaxNodeAnalysisContext context) =>
        context.ContainingSymbol is { } symbol && (Has(symbol, "LazyProxyAttribute") || symbol.ContainingType is { } type && Has(type, "LazyProxyAttribute"));

    private static bool Has(ISymbol symbol, string attribute) => symbol.GetAttributes().Any(a => IsNamed(a, attribute));

    private static bool IsNamed(AttributeData attribute, string name) =>
        attribute.AttributeClass is { ContainingNamespace.Name: "Fibra" } type && type.Name == name;
}
