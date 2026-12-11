using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProbablyOverhaul.DocGen;

internal static class ApiExtractor
{
    private static readonly SymbolDisplayFormat SignatureFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeModifiers | SymbolDisplayMemberOptions.IncludeConstantValue | SymbolDisplayMemberOptions.IncludeRef,
        parameterOptions: SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeDefaultValue,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static (HashSet<string> PublicTypeKeys, SidebarGroup Sidebar, int TypeCount) Generate(
        string repoRoot,
        Compilation compilation,
        IReadOnlyList<SyntaxTree> publicLayerTrees,
        OutputSet output)
    {
        var seen = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        foreach (var tree in publicLayerTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var decl in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(decl) is not INamedTypeSymbol sym) continue;
                if (!HostExtractor.IsPubliclyAccessible(sym)) continue;
                // Keep top-level public types (nested public types are rendered under their enclosing type or own anchor if referenced).
                string key = sym.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (!seen.ContainsKey(key)) seen[key] = sym.OriginalDefinition;
            }
            foreach (var del in tree.GetRoot().DescendantNodes().OfType<DelegateDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(del) is not INamedTypeSymbol sym) continue;
                if (!HostExtractor.IsPubliclyAccessible(sym)) continue;
                string key = sym.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (!seen.ContainsKey(key)) seen[key] = sym.OriginalDefinition;
            }
        }

        var publicKeys = new HashSet<string>(seen.Keys, StringComparer.Ordinal);
        var byNs = seen.Values
            .GroupBy(t => t.ContainingNamespace?.IsGlobalNamespace == false ? t.ContainingNamespace.ToDisplayString() : "(global)")
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

        var hub = new StringBuilder();
        hub.AppendLine("# 公开 API 参考");
        hub.AppendLine();
        string scopeTip = MarkdownFormat.Tip($"{byNs.Count} 个命名空间", "涵盖 src/core、src/base、src/feature、src/hosts 与 src/gameplay");
        hub.AppendLine($"共收录 **`{seen.Count}`** 个 `public` 类型，分布于 **{scopeTip}**。签名与摘要由 Roslyn 直接从源码提取。");
        hub.AppendLine();
        hub.AppendLine("| 命名空间 | 接口 | 类 | 结构 | 枚举 | 委托 | 合计 |");
        hub.AppendLine("| :--- | ---: | ---: | ---: | ---: | ---: | ---: |");

        var sidebarItems = new List<SidebarItem> { new() { Text = "命名空间总览", Link = "/reference/api/" } };
        foreach (var group in byNs)
        {
            var types = group
                .OrderBy(t => KindOrder(t.TypeKind))
                .ThenBy(t => MarkdownFormat.ShortType(t), StringComparer.Ordinal)
                .ToList();
            string ns = group.Key == "(global)" ? string.Empty : group.Key;
            string slug = MarkdownFormat.NamespaceSlug(ns);
            int ifaces = types.Count(t => t.TypeKind == TypeKind.Interface);
            int classes = types.Count(t => t.TypeKind == TypeKind.Class);
            int structs = types.Count(t => t.TypeKind == TypeKind.Struct);
            int enums = types.Count(t => t.TypeKind == TypeKind.Enum);
            int delegates = types.Count(t => t.TypeKind == TypeKind.Delegate);
            hub.AppendLine($"| [`{group.Key}`](/reference/api/{slug}) | {ifaces} | {classes} | {structs} | {enums} | {delegates} | {types.Count} |");

            RenderNamespacePage(repoRoot, group.Key, slug, types, output);
            string shortNs = group.Key.StartsWith("ProbablyOverhaul.", StringComparison.Ordinal)
                ? group.Key.Substring("ProbablyOverhaul.".Length)
                : group.Key;
            sidebarItems.Add(new SidebarItem { Text = $"{shortNs} ({types.Count})", Link = $"/reference/api/{slug}" });
        }

        output.AddMarkdown("web/reference/api/index.md", hub.ToString());
        return (publicKeys, new SidebarGroup { Text = "API 参考", Collapsed = true, Items = sidebarItems }, seen.Count);
    }

    private static void RenderNamespacePage(string repoRoot, string nsTitle, string slug, List<INamedTypeSymbol> types, OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# `{nsTitle}`");
        sb.AppendLine();
        sb.AppendLine($"本命名空间共 **{types.Count}** 个公开类型。");
        sb.AppendLine();

        foreach (var type in types)
        {
            string displayName = MarkdownFormat.ShortType(type);
            string kind = KindLabel(type);
            string anchor = MarkdownFormat.TypeAnchor(type);
            sb.AppendLine($"## `{displayName}` {{#{anchor}}}");
            sb.AppendLine();
            string summary = MarkdownFormat.EscapeProse(MarkdownFormat.Summary(type));
            if (!string.IsNullOrEmpty(summary))
            {
                sb.AppendLine(summary);
                sb.AppendLine();
            }
            string remarks = MarkdownFormat.EscapeProse(MarkdownFormat.Remarks(type));
            if (!string.IsNullOrEmpty(remarks))
            {
                sb.AppendLine($"> {remarks}");
                sb.AppendLine();
            }

            sb.AppendLine("```csharp");
            sb.AppendLine(FormatTypeHeader(type));
            sb.AppendLine("```");

            string rel = MarkdownFormat.RelPath(repoRoot, type);
            if (!string.IsNullOrEmpty(rel))
                sb.AppendLine($"<small>类型：{kind} · 源码：<code>{rel}</code></small>");
            sb.AppendLine();

            if (type.TypeKind == TypeKind.Delegate) continue;

            if (type.TypeKind == TypeKind.Enum)
            {
                var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).ToList();
                if (fields.Count > 0)
                {
                    sb.AppendLine("| 枚举值 | 数值 | 说明 |");
                    sb.AppendLine("| :--- | ---: | :--- |");
                    foreach (var f in fields)
                        sb.AppendLine($"| `{f.Name}` | `{f.ConstantValue}` | {MarkdownFormat.EscapeInlineText(MarkdownFormat.Summary(f))} |");
                    sb.AppendLine();
                }
                continue;
            }

            var members = new List<(string Tag, string Signature, string Summary)>();
            foreach (var ctor in type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public && !c.IsImplicitlyDeclared))
                members.Add(("ctor", FormatMember(ctor), MarkdownFormat.Summary(ctor)));

            foreach (var field in type.GetMembers().OfType<IFieldSymbol>()
                .Where(f => f.DeclaredAccessibility == Accessibility.Public && !f.IsImplicitlyDeclared && !f.IsConst)
                .OrderBy(f => f.IsStatic ? 0 : 1).ThenBy(f => f.Name, StringComparer.Ordinal))
            {
                string tag = field.Type.Name.StartsWith("ContentFlow", StringComparison.Ordinal) ? "flow"
                    : field.Type.Name is "HandlerSlot" or "IHandlerSlot" ? "slot"
                    : field.IsStatic ? "static field" : "field";
                members.Add((tag, FormatMember(field), MarkdownFormat.Summary(field)));
            }

            foreach (var constant in type.GetMembers().OfType<IFieldSymbol>()
                .Where(f => f.DeclaredAccessibility == Accessibility.Public && f.IsConst)
                .OrderBy(f => f.Name, StringComparer.Ordinal))
                members.Add(("const", FormatMember(constant), MarkdownFormat.Summary(constant)));

            foreach (var prop in type.GetMembers().OfType<IPropertySymbol>()
                .Where(p => p.DeclaredAccessibility == Accessibility.Public && !p.IsImplicitlyDeclared)
                .OrderBy(p => p.IsStatic ? 0 : 1).ThenBy(p => p.Name, StringComparer.Ordinal))
            {
                string tag = prop.Type.Name is "HandlerSlot" or "IHandlerSlot" ? "slot"
                    : prop.Type.Name is "IModifiableProperty" or "IWritableBaseProperty" or "ModifiableProperty" ? "modifiable"
                    : prop.Type.Name.StartsWith("ContentFlow", StringComparison.Ordinal) ? "flow"
                    : prop.IsStatic ? "static prop" : "prop";
                members.Add((tag, FormatMember(prop), MarkdownFormat.Summary(prop)));
            }

            foreach (var ev in type.GetMembers().OfType<IEventSymbol>()
                .Where(e => e.DeclaredAccessibility == Accessibility.Public && !e.IsImplicitlyDeclared)
                .OrderBy(e => e.Name, StringComparer.Ordinal))
                members.Add(("event", FormatMember(ev), MarkdownFormat.Summary(ev)));

            foreach (var method in type.GetMembers().OfType<IMethodSymbol>()
                .Where(m => m.DeclaredAccessibility == Accessibility.Public && m.MethodKind == MethodKind.Ordinary && !m.IsImplicitlyDeclared)
                .OrderBy(m => m.IsStatic ? 0 : 1).ThenBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Parameters.Length))
                members.Add((method.IsStatic ? "static" : "method", FormatMember(method), MarkdownFormat.Summary(method)));

            if (members.Count > 0)
            {
                sb.AppendLine("| 分类 | 签名 | 说明 |");
                sb.AppendLine("| :--- | :--- | :--- |");
                foreach (var (tag, sig, doc) in members)
                    sb.AppendLine($"| `{tag}` | {MarkdownFormat.Code(sig)} | {MarkdownFormat.EscapeInlineText(doc)} |");
                sb.AppendLine();
            }
        }

        output.AddMarkdown($"web/reference/api/{slug}.md", sb.ToString());
    }

    private static string FormatTypeHeader(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Delegate && type.DelegateInvokeMethod is { } invoke)
        {
            string ret = MarkdownFormat.ShortType(invoke.ReturnType);
            string parms = string.Join(", ", invoke.Parameters.Select(p => p.ToDisplayString(SignatureFormat)));
            return $"public delegate {ret} {MarkdownFormat.ShortType(type)}({parms});";
        }
        var mods = new List<string> { "public" };
        if (type.IsStatic) mods.Add("static");
        else if (type.TypeKind == TypeKind.Class && type.IsAbstract) mods.Add("abstract");
        else if (type.TypeKind == TypeKind.Class && type.IsSealed) mods.Add("sealed");
        if (type.IsReadOnly && type.TypeKind == TypeKind.Struct) mods.Add("readonly");
        mods.Add(type.TypeKind switch
        {
            TypeKind.Interface => "interface",
            TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
            TypeKind.Enum => "enum",
            _ => type.IsRecord ? "record" : "class"
        });
        var bases = new List<string>();
        if (type.TypeKind == TypeKind.Class && type.BaseType != null && type.BaseType.SpecialType != SpecialType.System_Object)
            bases.Add(MarkdownFormat.ShortType(type.BaseType));
        foreach (var iface in type.Interfaces)
            bases.Add(MarkdownFormat.ShortType(iface));
        string suffix = bases.Count > 0 ? " : " + string.Join(", ", bases) : string.Empty;
        return $"{string.Join(" ", mods)} {MarkdownFormat.ShortType(type)}{suffix}";
    }

    private static string FormatMember(ISymbol symbol)
    {
        string text = symbol.ToDisplayString(SignatureFormat);
        if (text.StartsWith("public ", StringComparison.Ordinal)) text = text.Substring(7);
        return text;
    }

    private static int KindOrder(TypeKind kind) => kind switch
    {
        TypeKind.Interface => 0,
        TypeKind.Class => 1,
        TypeKind.Struct => 2,
        TypeKind.Enum => 3,
        TypeKind.Delegate => 4,
        _ => 5
    };

    private static string KindLabel(INamedTypeSymbol type) => type.TypeKind switch
    {
        TypeKind.Interface => "interface",
        TypeKind.Struct => "struct",
        TypeKind.Enum => "enum",
        TypeKind.Delegate => "delegate",
        _ => type.IsStatic ? "static class" : type.IsAbstract ? "abstract class" : "class"
    };
}
