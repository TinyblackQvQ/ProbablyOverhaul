using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class ArchitectureAudit
{
    internal const string Upward = "PO-LAYER";
    internal const string HostForwarder = "PO-HOST-FORWARDER";
    internal const string Derived = "PO-DERIVED";
    internal const string Provider = "PO-PROVIDER";
    private readonly CSharpCompilation compilation;
    private readonly INamedTypeSymbol statefulHost, marketAccess, component, registration, flows, resource;
    private readonly HashSet<ISymbol> calendarPorts = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<SyntaxTree, int> layers;

    internal ArchitectureAudit(CSharpCompilation compilation)
    {
        this.compilation = compilation;
        statefulHost = compilation.GetTypeByMetadataName("ProbablyOverhaul.Components.StatefulComponentHost");
        foreach (var name in new[] {"ProbablyOverhaul.NewGame.IRunWorldCalendar", "ProbablyOverhaul.Shop.IMarketPrices",
            "ProbablyOverhaul.Shop.IMarketEventCalendar", "ProbablyOverhaul.Shop.IOutingEventCalendar", "ProbablyOverhaul.Shop.IWeeklyLotteryCalendar"})
            if (compilation.GetTypeByMetadataName(name) is {} port) calendarPorts.Add(port);
        marketAccess = compilation.GetTypeByMetadataName("ProbablyOverhaul.Shop.MarketCalendars");
        component = compilation.GetTypeByMetadataName("ProbablyOverhaul.Components.IComponent");
        registration = compilation.GetTypeByMetadataName("ProbablyOverhaul.Content.RegistrationPlan");
        flows = compilation.GetTypeByMetadataName("ProbablyOverhaul.Content.BuiltInFlows");
        resource = compilation.GetTypeByMetadataName("ProbablyOverhaul.Resources.ResourceId");
        layers = compilation.SyntaxTrees.ToDictionary(s => s, s => Layer(s.FilePath));
    }

    private static int Layer(string path) => Path.GetRelativePath("src", path).Split(Path.DirectorySeparatorChar)[0] switch
    {
        "core" => 0, "base" or "feature" => 1, "hosts" => 2, "gameplay" => 3, _ => -1
    };

    internal void Check(SyntaxTree tree, List<string> errors)
    {
        int layer = layers[tree];
        if (layer < 0) return;
        var model = compilation.GetSemanticModel(tree);
        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            if (layer == 2 && node is PropertyDeclarationSyntax property && ForwardsHostComponent(property, model))
                Report(property, HostForwarder, "query the capability on the host directly");
            if (node is ArgumentSyntax id && IsBuiltInPerk(id, model) && !InRegistration(id, model, "Perks"))
                Report(id, Provider, "built-in perk identity belongs in the perk registration callback");
            if (layer < 3 && node is SimpleNameSyntax name)
            {
                var symbol = model.GetSymbolInfo(name).Symbol;
                var provider = symbol switch
                {
                    INamedTypeSymbol type => type,
                    IMethodSymbol method => (method.ReducedFrom ?? method).ContainingType,
                    IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType,
                    _ => null
                };
                if (provider?.Locations.Any(loc => loc.IsInSource && layers[loc.SourceTree] > layer) == true)
                    Report(name, Upward, $"lower layer depends on {provider.ToDisplayString()}");
            }
            if (node is SimpleNameSyntax { Identifier.ValueText: "GetMarket" or "Calendar" } legacy && IsLegacyRead(model.GetSymbolInfo(legacy).Symbol))
                Report(legacy, Provider, "consume the registered calendar capability instead of the legacy concrete accessor");
            if (node is SimpleNameSyntax {Identifier.ValueText: "Owned"} perks &&
                model.GetSymbolInfo(perks).Symbol is IPropertySymbol owned && owned.ContainingType.ToDisplayString() == "ProbablyOverhaul.Players.PlayerPerks" &&
                !ReadsPerkList(perks, model, owned.ContainingType))
                Report(perks, Provider, "read the installed player effect instead of inspecting the player's owned perks");
            var testedType = node switch
            {
                CastExpressionSyntax cast => cast.Type,
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression) || binary.IsKind(SyntaxKind.AsExpression) => binary.Right as TypeSyntax,
                DeclarationPatternSyntax declaration => declaration.Type,
                TypePatternSyntax typePattern => typePattern.Type,
                RecursivePatternSyntax recursive => recursive.Type,
                ObjectCreationExpressionSyntax creation => creation.Type,
                TypeOfExpressionSyntax typeOf => typeOf.Type,
                _ => null
            };
            if (testedType == null || model.GetTypeInfo(testedType).Type is not INamedTypeSymbol {TypeKind: TypeKind.Class} target) continue;
            var containing = model.GetEnclosingSymbol(node.SpanStart);
            var owner = containing?.ContainingType;
            if (owner != null && AncestorOf(owner, target) && !Same(target.ContainingType, owner) &&
                !(node is ObjectCreationExpressionSyntax && InRegistration(node, model)))
                Report(testedType, Derived, $"{owner.Name} narrows to its own subclass {target.Name}");

            var operand = node switch
            {
                CastExpressionSyntax cast => cast.Expression,
                BinaryExpressionSyntax binary => binary.Left,
                PatternSyntax pattern => pattern.Ancestors().Select(n => n switch
                    {
                        IsPatternExpressionSyntax test => test.Expression,
                        SwitchExpressionSyntax selection => selection.GoverningExpression,
                        SwitchStatementSyntax selection => selection.Expression,
                        _ => null
                    }).FirstOrDefault(e => e != null),
                _ => null
            };
            if (operand == null || model.GetTypeInfo(operand).Type is not INamedTypeSymbol {TypeKind: TypeKind.Interface} contract) continue;
            if (target.AllInterfaces.Any(i => Same(i, contract)) &&
                (calendarPorts.Contains(contract) && !IsLegacyRead(containing) ||
                 FromComponentLookup(operand, model) && !RebindsOwnProvider(node, operand, contract, target, model)))
                Report(testedType, Provider, $"consume {contract.Name} through its public contract instead of requiring {target.Name}");
        }
        void Report(SyntaxNode node, string rule, string message) =>
            errors.Add($"{tree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} {rule} {message}");
    }

    private bool ForwardsHostComponent(PropertyDeclarationSyntax property, SemanticModel model)
    {
        if (statefulHost == null || model.GetDeclaredSymbol(property) is not { DeclaredAccessibility: Accessibility.Public } symbol ||
            !AncestorOf(statefulHost, symbol.ContainingType)) return false;
        var getter = property.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
        var value = property.ExpressionBody?.Expression ?? getter?.ExpressionBody?.Expression ??
            (getter?.Body?.Statements.Count == 1 && getter.Body.Statements[0] is ReturnStatementSyntax statement ? statement.Expression : null);
        if (value is not InvocationExpressionSyntax lookup || lookup.Expression is MemberAccessExpressionSyntax { Expression: not ThisExpressionSyntax } ||
            model.GetSymbolInfo(lookup).Symbol is not IMethodSymbol { Name: "Get", TypeArguments.Length: 1, Parameters.Length: 0 } method)
            return false;
        return Same(method.TypeArguments[0], symbol.Type) &&
            (Same(method.ContainingType, statefulHost) || AncestorOf(method.ContainingType, statefulHost));
    }

    private static bool ReadsPerkList(SimpleNameSyntax access, SemanticModel model, INamedTypeSymbol player)
    {
        var method = model.GetEnclosingSymbol(access.SpanStart);
        if (Same(method?.ContainingType, player)) return true;
        // Perk editing operates on a supplied definition. Windows may enumerate the current list for display.
        if (method is IMethodSymbol edit && edit.Parameters.Any(p => p.Type.ToDisplayString() == "ProbablyOverhaul.Perks.PerkDefinition")) return true;
        return access.Parent is MemberAccessExpressionSyntax {Parent: ForEachStatementSyntax loop} read && loop.Expression == read &&
            method?.ContainingType?.AllInterfaces.Any(i => i.ToDisplayString() == "ProbablyOverhaul.Scenes.IWindow") == true;
    }

    private bool IsBuiltInPerk(ArgumentSyntax argument, SemanticModel model)
    {
        if (argument.Expression is not LiteralExpressionSyntax && argument.Expression is not IdentifierNameSyntax &&
            argument.Expression is not BinaryExpressionSyntax) return false;
        if (argument.Parent is not ArgumentListSyntax list || list.Arguments.Count == 0) return false;
        var owner = list.Parent;
        if (owner is InvocationExpressionSyntax && list.Arguments.Count == 1 &&
            model.GetConstantValue(argument.Expression) is {HasValue: true, Value: string id} &&
            (id.StartsWith("ps::perk/", StringComparison.Ordinal) || id.StartsWith("probablystolen::perk/", StringComparison.Ordinal)))
            return model.GetSymbolInfo(owner).Symbol is IMethodSymbol {Name: "Parse"} parse && Same(parse.ContainingType, resource);
        return owner is BaseObjectCreationExpressionSyntax && list.Arguments.Count == 3 && list.Arguments[1] == argument &&
            model.GetConstantValue(argument.Expression) is {Value: "perk"} &&
            model.GetConstantValue(list.Arguments[0].Expression) is {Value: "ps" or "probablystolen"} &&
            Same(model.GetTypeInfo((ExpressionSyntax)owner).Type, resource);
    }

    private bool InRegistration(SyntaxNode node, SemanticModel model, string flow = null)
    {
        var callback = node.Ancestors().OfType<AnonymousFunctionExpressionSyntax>().FirstOrDefault();
        if (callback?.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } ||
            model.GetSymbolInfo(call).Symbol is not IMethodSymbol {Name: "OnRegister" or "OnPostRegister"} method ||
            !Same(method.ContainingType, registration)) return false;
        if (flow == null) return true;
        var key = model.GetSymbolInfo(call.ArgumentList.Arguments[0].Expression).Symbol;
        return key?.Name == flow && Same(key.ContainingType, flows);
    }

    // A provider can reassemble its own model after restore and retain any independently installed model.
    // Require the same host, contract, local and constructed type in the guarded Set call.
    private static bool RebindsOwnProvider(SyntaxNode test, ExpressionSyntax operand, INamedTypeSymbol contract,
        INamedTypeSymbol target, SemanticModel model)
    {
        if (test.Parent is not BinaryExpressionSyntax either || !either.IsKind(SyntaxKind.LogicalOrExpression) ||
            either.Right != test || either.Parent is not IfStatementSyntax branch || branch.Condition != either ||
            either.Left is not PrefixUnaryExpressionSyntax negation || !negation.IsKind(SyntaxKind.LogicalNotExpression) ||
            negation.Operand is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax get } lookup ||
            model.GetSymbolInfo(lookup).Symbol is not IMethodSymbol {Name: "TryGet",TypeArguments.Length: 1} getMethod ||
            !Same(getMethod.TypeArguments[0], contract) || model.GetSymbolInfo(operand).Symbol is not ILocalSymbol local ||
            !lookup.DescendantNodes().OfType<SingleVariableDesignationSyntax>().Any(d => Same(model.GetDeclaredSymbol(d),local)))
            return false;
        var host = model.GetSymbolInfo(get.Expression).Symbol;
        if (host == null) return false;
        bool initialized = branch.Statement.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
            Same(model.GetSymbolInfo(a.Left).Symbol,local) && a.Right is BaseObjectCreationExpressionSyntax &&
            Same(model.GetTypeInfo(a.Right).Type,target));
        return initialized && branch.Statement.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
            call.Expression is MemberAccessExpressionSyntax set && Same(model.GetSymbolInfo(set.Expression).Symbol,host) &&
            model.GetSymbolInfo(call).Symbol is IMethodSymbol {Name: "Set",TypeArguments.Length: 1} method &&
            Same(method.TypeArguments[0],contract) && call.ArgumentList.Arguments.Count == 1 &&
            Same(model.GetSymbolInfo(call.ArgumentList.Arguments[0].Expression).Symbol,local));
    }

    private bool FromComponentLookup(ExpressionSyntax operand, SemanticModel model)
    {
        while (operand is ParenthesizedExpressionSyntax parens) operand = parens.Expression;
        if (operand is InvocationExpressionSyntax call) return IsContractLookup(call, model);
        if (model.GetSymbolInfo(operand).Symbol is not ILocalSymbol local) return false;
        foreach (var syntax in local.DeclaringSyntaxReferences)
        {
            var declaration = syntax.GetSyntax();
            if (declaration is VariableDeclaratorSyntax {Initializer.Value: InvocationExpressionSyntax init} && IsContractLookup(init, model)) return true;
            if (declaration is SingleVariableDesignationSyntax && declaration.Ancestors().OfType<ArgumentSyntax>().FirstOrDefault()
                is {Parent.Parent: InvocationExpressionSyntax read} && IsContractLookup(read, model)) return true;
        }
        return false;
    }

    private bool IsContractLookup(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol {Name: "Get" or "TryGet", TypeArguments.Length: 1} method) return false;
        var type = method.TypeArguments[0];
        return type.TypeKind == TypeKind.Interface && (Same(type, component) || type.AllInterfaces.Any(i => Same(i, component)));
    }

    private bool IsLegacyRead(ISymbol symbol)
    {
        if (symbol is IMethodSymbol { AssociatedSymbol: IPropertySymbol property }) symbol = property;
        if (symbol is IPropertySymbol {Name: "Calendar"} accessor)
            return accessor.ContainingType.ToDisplayString() is "ProbablyOverhaul.Shop.OpeningMarketDay" or "ProbablyOverhaul.Shop.OpenedMarketDay" &&
                accessor.Type.ToDisplayString() == "ProbablyOverhaul.Shop.WorldMarketCalendar";
        var method = symbol as IMethodSymbol;
        method = method?.ReducedFrom ?? method;
        return method is {Name: "GetMarket", IsExtensionMethod: true, Parameters.Length: 1} && Same(method.ContainingType, marketAccess)
            && method.Parameters[0].Type.ToDisplayString() == "ProbablyOverhaul.Shop.ShopSession"
            && method.ReturnType.ToDisplayString() == "ProbablyOverhaul.Shop.WorldMarketCalendar";
    }

    private static bool AncestorOf(INamedTypeSymbol owner, INamedTypeSymbol child)
    {
        for (var parent = child.BaseType; parent != null; parent = parent.BaseType)
            if (Same(parent.OriginalDefinition, owner.OriginalDefinition)) return true;
        return false;
    }
    private static bool Same(ISymbol first, ISymbol second) => SymbolEqualityComparer.Default.Equals(first, second);
}
