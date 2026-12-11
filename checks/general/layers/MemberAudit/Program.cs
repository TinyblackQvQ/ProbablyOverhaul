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
var boundContracts = new HashSet<string>(StringComparer.Ordinal) { "global::ProbablyOverhaul.Items.IDynamicItemShape" };
var contractLookups = new List<(string Location, string Contract, bool Required)>();
var implementedContracts = new HashSet<string>(StringComparer.Ordinal);
var adapterPaths = Directory.Exists(Path.Combine("src", "adapters"))
    ? Directory.EnumerateFiles(Path.Combine("src", "adapters"), "*.cs", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal)
    : Enumerable.Empty<string>();
var adapterTrees = adapterPaths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path)).ToArray();
var auditCompilation = CSharpCompilation.Create("MemberAuditContracts", trees.Concat(adapterTrees), compilation.References);
var iComponent = auditCompilation.GetTypeByMetadataName("ProbablyOverhaul.Components.IComponent");
foreach (var syntax in trees.Concat(adapterTrees))
{
    var model = auditCompilation.GetSemanticModel(syntax);
    var root = syntax.GetRoot();
    foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
    {
        if (typeDecl is InterfaceDeclarationSyntax) continue;
        if (model.GetDeclaredSymbol(typeDecl) is not INamedTypeSymbol declared || declared.IsAbstract) continue;
        if (Implements(declared, iComponent))
        {
            implementedContracts.Add(ContractKey(declared));
            foreach (var iface in declared.AllInterfaces)
                if (Implements(iface, iComponent)) implementedContracts.Add(ContractKey(iface));
            for (var b = declared.BaseType; b != null && Implements(b, iComponent); b = b.BaseType)
                implementedContracts.Add(ContractKey(b));
        }
    }
    foreach (var use in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
    {
        var (nameSyntax, receiver) = use.Expression switch
        {
            MemberAccessExpressionSyntax access => (access.Name, access.Expression),
            MemberBindingExpressionSyntax binding when use.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault() is { } conditional =>
                (binding.Name, conditional.Expression),
            SimpleNameSyntax simple => (simple, (ExpressionSyntax)null),
            _ => (null, null)
        };
        if (nameSyntax == null) continue;
        string methodName = nameSyntax.Identifier.ValueText;
        bool isBind = methodName is "Add" or "Set" or "SetSharedComponent" or "Bind" or "SetWindowBuilder";
        bool isLookup = methodName is "Get" or "TryGet";
        if (!isBind && !isLookup) continue;
        INamedTypeSymbol argType = null;
        if (nameSyntax is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Count == 1)
            argType = model.GetTypeInfo(generic.TypeArgumentList.Arguments[0]).Type as INamedTypeSymbol;
        else if (model.GetSymbolInfo(use).Symbol is IMethodSymbol symbol && symbol.TypeArguments.Length == 1)
            argType = symbol.TypeArguments[0] as INamedTypeSymbol;
        if (argType == null || argType.TypeKind is TypeKind.TypeParameter or TypeKind.Error || !Implements(argType, iComponent)) continue;
        var receiverType = receiver == null
            ? model.GetEnclosingSymbol(use.SpanStart)?.ContainingType
            : model.GetTypeInfo(receiver).Type as INamedTypeSymbol;
        if (receiverType == null) continue;
        if (isBind && IsBindingReceiver(receiverType))
            boundContracts.Add(ContractKey(argType));
        else if (isLookup && IsLookupReceiver(receiverType))
            contractLookups.Add((Location(use), ContractKey(argType), methodName == "Get"));
    }
}
var reportedContracts = new HashSet<string>(StringComparer.Ordinal);
foreach (var entry in contractLookups)
{
    if (boundContracts.Contains(entry.Contract)) continue;
    if (!entry.Required && !implementedContracts.Contains(entry.Contract)) continue;
    if (reportedContracts.Add(entry.Contract))
        violations.Add($"{entry.Location} component contract is queried via {(entry.Required ? "Get" : "TryGet")}<T> without any matching Add/Set registration in src/: {entry.Contract}");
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

static bool Implements(INamedTypeSymbol type, INamedTypeSymbol target) =>
    target != null && (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, target) ||
        type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, target)));

static string ContractKey(INamedTypeSymbol type) =>
    type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

static bool IsBindingReceiver(INamedTypeSymbol type) =>
    HasTypeOrBase(type, "ProbablyOverhaul.Items.ItemBuilder") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Items.SharedItemComponents") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Content.ItemWriter") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Components.ComponentHost");

static bool IsLookupReceiver(INamedTypeSymbol type) =>
    HasTypeOrBase(type, "ProbablyOverhaul.Items.ItemBuilder") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Items.ItemComponents") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Items.IGameItem") ||
    HasTypeOrBase(type, "ProbablyOverhaul.Components.IComponentHost");

static bool HasTypeOrBase(INamedTypeSymbol type, string fullName)
{
    for (var current = type; current != null; current = current.BaseType)
        if (current.OriginalDefinition.ToDisplayString() == fullName) return true;
    return type.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() == fullName);
}

sealed class Counts
{
    public int Files, InstanceFields, PublicScalarProperties, PublicMethods, FunctionSlots, Modifiable, RawDelegates;
}
