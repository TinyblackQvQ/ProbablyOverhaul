using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace ProbablyOverhaul.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class ContentEntryGenerator : IIncrementalGenerator
{
    private const string Content = "ProbablyOverhaul.Content.";
    private const string Api = "global::" + Content;
    private static readonly DiagnosticDescriptor InvalidAdapter = Error("POCE001", "Invalid content adapter",
        "Use an accessible concrete adapter with a parameterless constructor implementing one IContentEntryAdapter<T>");
    private static readonly DiagnosticDescriptor InvalidFactory = Error("POCE002", "Invalid content factory",
        "Expected an accessible concrete class with a (ResourceId) constructor, or an accessible static factory with zero or one ResourceId parameter, producing '{0}': {1}");
    private static readonly DiagnosticDescriptor InvalidId = Error("POCE003", "Invalid content ID",
        "Supply a nonempty local resource ID without ':'");
    private static readonly DiagnosticDescriptor Duplicate = Error("POCE004", "Duplicate content entry",
        "The local ID '{0}' is declared more than once for adapter '{1}' in this assembly");

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, "ContentRegistration", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var entries = context.SyntaxProvider.ForAttributeWithMetadataName(Content + "ContentEntryAttribute",
            static (_, _) => true, Analyze);
        context.RegisterSourceOutput(entries.Collect(), Emit);
    }

    private sealed record Entry(string Adapter, string ValueType, string LocalId, string Factory);
    private sealed record Declaration(Location Location, Entry Entry, Diagnostic Error);

    private static Declaration Analyze(GeneratorAttributeSyntaxContext context, CancellationToken cancellation)
    {
        var attribute = context.Attributes[0];
        var location = attribute.ApplicationSyntaxReference.GetSyntax(cancellation).GetLocation();
        Declaration Reject(DiagnosticDescriptor descriptor, params object[] args) =>
            new(location, null, Diagnostic.Create(descriptor, location, args));

        var args = attribute.ConstructorArguments;
        if (args.Length != 2 || args[1].Value is not string localId || string.IsNullOrWhiteSpace(localId) || localId.Contains(':'))
            return Reject(InvalidId);

        var compilation = (CSharpCompilation)context.SemanticModel.Compilation;
        var contract = compilation.GetTypeByMetadataName(Content + "IContentEntryAdapter`1");
        var resourceId = compilation.GetTypeByMetadataName("ProbablyOverhaul.Resources.ResourceId");
        if (args[0].Value is not INamedTypeSymbol adapter || adapter.IsAbstract || adapter.IsUnboundGenericType ||
            !Accessible(adapter) || !adapter.InstanceConstructors.Any(c => c.Parameters.Length == 0 && Accessible(c)))
            return Reject(InvalidAdapter);

        var contracts = adapter.AllInterfaces.Where(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, contract)).ToArray();
        if (contracts.Length != 1) return Reject(InvalidAdapter);
        var valueType = contracts[0].TypeArguments[0];
        var target = context.TargetSymbol;
        string expression = null;
        ITypeSymbol result = null;
        switch (target)
        {
            case INamedTypeSymbol type when type.TypeKind == TypeKind.Class && !type.IsAbstract && Accessible(type) &&
                ClosedDeclaration(type) && type.InstanceConstructors.Any(c => TakesId(c) && Accessible(c)):
                result = type;
                expression = $"new {Name(type)}(id)";
                break;
            case IMethodSymbol method when method.MethodKind == MethodKind.Ordinary && method.IsStatic && !method.IsAbstract && !method.IsGenericMethod &&
                !method.ReturnsVoid && Accessible(method) && ClosedDeclaration(method.ContainingType) &&
                (method.Parameters.Length == 0 || TakesId(method)):
                result = method.ReturnType;
                string argument = method.Parameters.Length == 0 ? "" : "id";
                expression = $"{Name(method.ContainingType)}.@{method.Name}({argument})";
                break;
        }
        if (result == null || !compilation.ClassifyConversion(result, valueType).IsImplicit)
            return Reject(InvalidFactory, Name(valueType), target.ToDisplayString());
        return new(location, new Entry(Name(adapter), Name(valueType), localId, expression), null);

        bool Accessible(ISymbol symbol)
        {
            for (var owner = symbol as INamedTypeSymbol ?? symbol.ContainingType; owner != null; owner = owner.ContainingType)
                if (owner.IsFileLocal) return false;
            return compilation.IsSymbolAccessibleWithin(symbol, compilation.Assembly);
        }
        bool TakesId(IMethodSymbol method) => method.Parameters.Length == 1 && method.Parameters[0].RefKind == RefKind.None &&
            SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, resourceId);
    }

    private static bool ClosedDeclaration(INamedTypeSymbol type)
    {
        for (; type != null; type = type.ContainingType)
            if (type.Arity != 0) return false;
        return true;
    }
    private static string Name(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void Emit(SourceProductionContext context, ImmutableArray<Declaration> declarations)
    {
        var valid = new List<Declaration>();
        foreach (var declaration in declarations)
        {
            if (declaration.Error != null) context.ReportDiagnostic(declaration.Error);
            else valid.Add(declaration);
        }
        var source = new StringBuilder().AppendLine("// <auto-generated/>")
            .AppendLine("namespace ProbablyOverhaul.Generated").AppendLine("{")
            .AppendLine("    internal static class ContentEntries").AppendLine("    {");
        var bindings = new StringBuilder();
        int index = 0;
        foreach (var group in valid.GroupBy(d => d.Entry.Adapter).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            string value = group.First().Entry.ValueType;
            string entryType = $"{Api}ContentDeclaration<{value}>";
            string field = "entries" + index++;
            source.AppendLine($"        private static readonly global::System.Collections.Generic.IReadOnlyList<{entryType}> {field} =")
                .AppendLine($"            global::System.Array.AsReadOnly(new {entryType}[]")
                .AppendLine("            {");
            foreach (var ids in group.GroupBy(d => d.Entry.LocalId).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                if (ids.Count() > 1)
                {
                    foreach (var d in ids) context.ReportDiagnostic(Diagnostic.Create(Duplicate, d.Location, ids.Key, group.Key));
                    continue;
                }
                var entry = ids.First().Entry;
                string literal = SymbolDisplay.FormatLiteral(entry.LocalId, quote: true);
                source.AppendLine($"                new {entryType}({literal}, static id => {entry.Factory}),");
            }
            source.AppendLine("            });");
            bindings.AppendLine($"            (({Api}IContentEntryAdapter<{value}>)new {group.Key}()).Bind(plan, {field});");
        }
        source.AppendLine($"        internal static void AddTo({Api}RegistrationPlan plan)")
            .AppendLine("        {").Append(bindings).AppendLine("        }").AppendLine("    }").AppendLine("}");
        context.AddSource("ContentEntries.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }
}
