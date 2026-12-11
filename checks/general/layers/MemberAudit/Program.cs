using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Run from the repository root. --members lists registration candidates for review by their owners.
var coreNamespaces = new Dictionary<string, string> {
    ["components"] = "ProbablyOverhaul.Components", ["registration"] = "ProbablyOverhaul.Content",
    ["resources"] = "ProbablyOverhaul.Resources", ["runtime"] = "ProbablyOverhaul.Runtime"
};
bool listMembers = args.Contains("--members");
bool listHelpers = args.Contains("--helpers");
var violations = new List<string>();
var counts = new SortedDictionary<string, Counts>(StringComparer.Ordinal);
var paths = new[] { "core", "base", "feature", "hosts", "gameplay" }
    .SelectMany(layer => Directory.EnumerateFiles(Path.Combine("src", layer), "*.cs", SearchOption.AllDirectories))
    .OrderBy(path => path, StringComparer.Ordinal);
var trees = paths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path)).ToArray();
// Local enum and delegate declarations and CLR scalar types resolve without loading game or Unity assemblies.
var compilation = CSharpCompilation.Create("MemberAudit", trees, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
ArchitectureExamples.Verify();
var architecture = new ArchitectureAudit(compilation);
foreach (var syntax in trees)
{
    string path = syntax.FilePath;
    var parts = Path.GetRelativePath("src", path).Split(Path.DirectorySeparatorChar);
    var layer = parts[0];
    architecture.Check(syntax, violations);
    if (layer == "base" || layer == "feature") continue;
    string group = parts.Length > 2 ? layer + "/" + parts[1] : layer;
    if (!counts.TryGetValue(group, out var count)) counts[group] = count = new Counts();
    count.Files++;
    var tree = syntax.GetRoot();
    if (layer == "core")
    {
        var namespaces = tree.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
        if (!coreNamespaces.TryGetValue(parts[1], out var expected) || namespaces.Length == 0 ||
            namespaces.Any(ns => ns.Name.ToString() != expected))
            violations.Add(path + " is outside the Core registration and lifecycle boundary.");
        continue;
    }
    var model = compilation.GetSemanticModel(syntax);
    foreach (var field in tree.DescendantNodes().OfType<FieldDeclarationSyntax>())
    {
        if (field.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
        bool shared = field.Modifiers.Any(SyntaxKind.StaticKeyword);
        bool readOnly = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
        if (!shared) count.InstanceFields += field.Declaration.Variables.Count;
        if (shared && readOnly) continue;
        bool exposed = HasApiVisibility(field.Modifiers) && field.Ancestors().OfType<TypeDeclarationSyntax>().All(t => HasApiVisibility(t.Modifiers));
        bool scalar = IsScalar(model.GetTypeInfo(field.Declaration.Type).Type);
        if (scalar && (HasApiVisibility(field.Modifiers) || field.Modifiers.Any(SyntaxKind.InternalKeyword)))
            violations.Add(Location(field) + " expose scalar data through a property or a component operation: " + field.Declaration);
        else if (listMembers && (exposed || shared))
            Console.WriteLine($"{Location(field)} {(shared ? "mutable static" : "public complex field")} {field.Declaration}");
    }
    foreach (var method in tree.DescendantNodes().OfType<MethodDeclarationSyntax>())
    {
        if (!method.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            if (IsPublicMember(method, method.Modifiers)) count.PublicMethods++;
            continue;
        }
        // Inspect the method's own execution. Deferred registration callbacks have their own lifetime.
        bool writesBase = false, writesModifier = false;
        var operations = listHelpers ? new SortedSet<string>(StringComparer.Ordinal) : null;
        foreach (var use in method.DescendantNodes(n => n is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
            .OfType<InvocationExpressionSyntax>())
        {
            var (name, receiver) = use.Expression switch
            {
                MemberAccessExpressionSyntax access => (access.Name.Identifier.ValueText, access.Expression),
                MemberBindingExpressionSyntax binding when use.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault() is { } conditional =>
                    (binding.Name.Identifier.ValueText, conditional.Expression),
                _ => ((string)null, (ExpressionSyntax)null)
            };
            if (name is not ("Set" or "SetBase" or "SetModifier" or "RemoveModifier" or "Subscribe" or "Observe" or
                "Publish" or "Transfer" or "RestoreItem" or "TryEnqueue" or "TryEnqueueRegular" or "Buy" or "Sell" or "Destroy")) continue;
            var type = model.GetTypeInfo(receiver).Type;
            bool playerData = type?.ToDisplayString() == "ProbablyOverhaul.Players.PlayerProperties";
            bool property = type?.ContainingNamespace?.ToDisplayString() == "ProbablyOverhaul.Components" &&
                type.Name is "IModifiableProperty" or "IWritableBaseProperty" or "ModifiableProperty";
            writesBase |= playerData && name == "Set" || property && name == "SetBase";
            writesModifier |= (playerData || property) && name is "SetModifier" or "RemoveModifier";
            if (listHelpers && (name != "Set" || playerData)) operations.Add(name);
        }
        if (writesBase && writesModifier)
            violations.Add(Location(method) + " static helper writes both a base value and a derived modifier; bind the effect to its owner.");
        if (operations is { Count: > 0 })
            Console.WriteLine($"helper candidate {Location(method)} {((TypeDeclarationSyntax)method.Parent).Identifier}.{method.Identifier} [{string.Join(", ", operations)}]");
    }
    foreach (var property in tree.DescendantNodes().OfType<PropertyDeclarationSyntax>())
    {
        if (!IsPublicMember(property, property.Modifiers)) continue;
        var type = model.GetTypeInfo(property.Type).Type;
        if (!property.Modifiers.Any(SyntaxKind.StaticKeyword) && IsScalar(type)) count.PublicScalarProperties++;
        string generic = type?.Name;
        if (generic is "HandlerSlot" or "IHandlerSlot") count.FunctionSlots++;
        if (generic is "IWritableBaseProperty" or "IModifiableProperty" or "ModifiableProperty") count.Modifiable++;
        if (type?.TypeKind == TypeKind.Delegate)
        {
            count.RawDelegates++;
            for (var owner = model.GetDeclaredSymbol(property)?.ContainingType; owner != null; owner = owner.BaseType)
                if (owner.ToDisplayString() == "ProbablyOverhaul.Content.FunctionDefinition")
                {
                    violations.Add(Location(property) + " expose registered behavior through a handler slot: " + property.Identifier);
                    break;
                }
            if (listMembers) Console.WriteLine($"{Location(property)} {((TypeDeclarationSyntax)property.Parent).Identifier}.{property.Identifier}: {property.Type}");
        }
    }
}
Console.WriteLine("module | files | instance fields | public scalar properties | public instance methods | public function slots | public modifiable properties | direct public delegates");
foreach (var (group, c) in counts)
    Console.WriteLine(group.StartsWith("core/", StringComparison.Ordinal)
        ? $"{group} | {c.Files} | - | - | - | - | - | -"
        : $"{group} | {c.Files} | {c.InstanceFields} | {c.PublicScalarProperties} | {c.PublicMethods} | {c.FunctionSlots} | {c.Modifiable} | {c.RawDelegates}");
foreach (var problem in violations) Console.Error.WriteLine(problem);
return violations.Count == 0 ? 0 : 1;

static bool IsScalar(ITypeSymbol type)
{
    if (type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        type = named.TypeArguments[0];
    return type?.TypeKind == TypeKind.Enum || type?.SpecialType is >= SpecialType.System_Boolean and <= SpecialType.System_String;
}

static bool IsPublicMember(MemberDeclarationSyntax member, SyntaxTokenList modifiers) =>
    (modifiers.Any(SyntaxKind.PublicKeyword) || member.Parent is InterfaceDeclarationSyntax && !modifiers.Any(SyntaxKind.PrivateKeyword)) &&
    member.Ancestors().OfType<TypeDeclarationSyntax>().All(t => HasApiVisibility(t.Modifiers));

static bool HasApiVisibility(SyntaxTokenList modifiers) =>
    modifiers.Any(SyntaxKind.PublicKeyword) || modifiers.Any(SyntaxKind.ProtectedKeyword);
static string Location(SyntaxNode node) =>
    $"{node.SyntaxTree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

sealed class Counts
{
    public int Files, InstanceFields, PublicScalarProperties, PublicMethods, FunctionSlots, Modifiable, RawDelegates;
}
