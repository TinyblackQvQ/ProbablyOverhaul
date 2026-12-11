using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProbablyOverhaul.DocGen;

internal sealed class FlowInfo
{
    public string ShortId { get; set; }
    public string FullId => "ps::flow/" + ShortId;
    public string PrimarySymbol { get; set; }
    public ISymbol PrimaryMember { get; set; }
    public List<string> Aliases { get; } = new();
    public ITypeSymbol WriterType { get; set; }
    public ITypeSymbol ResultType { get; set; }
    public ITypeSymbol ElementType { get; set; }
    public string DeclaredFile { get; set; }
    public int DeclaredLine { get; set; }
    public string DefineFile { get; set; }
    public int DefineLine { get; set; }
    public int? SequenceOrder { get; set; }
    public SortedSet<string> ExplicitAfter { get; } = new(StringComparer.Ordinal);
    public string Summary { get; set; }
    public string BucketKey { get; set; }
    public bool Unmapped { get; set; }
}

internal static class FlowExtractor
{
    private sealed class RawFlowDecl
    {
        public ISymbol Symbol;
        public string DisplayName;
        public ITypeSymbol WriterType;
        public ITypeSymbol ResultType;
        public string ShortId;
        public ISymbol AliasTarget;
        public string File;
        public int Line;
        public string Summary;
    }

    public static (List<FlowInfo> Flows, SidebarGroup Sidebar, List<string> Warnings) Generate(
        string repoRoot,
        string gameVersion,
        Compilation compilation,
        IReadOnlyList<SyntaxTree> trees,
        DomainCatalog domains,
        IReadOnlySet<string> publicApiKeys,
        OutputSet output)
    {
        var contentFlowDef = compilation.GetTypeByMetadataName("ProbablyOverhaul.Content.ContentFlow`2");
        var declsBySymbol = new Dictionary<ISymbol, RawFlowDecl>(SymbolEqualityComparer.Default);
        var modelCache = new Dictionary<SyntaxTree, SemanticModel>();
        SemanticModel ModelOf(SyntaxTree t)
        {
            if (!modelCache.TryGetValue(t, out var m)) modelCache[t] = m = compilation.GetSemanticModel(t);
            return m;
        }

        // 1. Collect all public static ContentFlow<TWriter, TResult> fields and properties.
        foreach (var tree in trees)
        {
            var model = ModelOf(tree);
            var root = tree.GetRoot();
            string rel = Path.GetRelativePath(repoRoot, tree.FilePath).Replace('\\', '/');

            foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                foreach (var variable in field.Declaration.Variables)
                {
                    if (model.GetDeclaredSymbol(variable) is not IFieldSymbol sym) continue;
                    if (!sym.IsStatic || sym.DeclaredAccessibility != Accessibility.Public) continue;
                    if (sym.Type is not INamedTypeSymbol named || !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, contentFlowDef))
                        continue;
                    var raw = BuildDecl(sym, named, variable.Initializer?.Value, model, rel, variable.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
                    raw.Summary = MarkdownFormat.Summary(sym);
                    if (string.IsNullOrEmpty(raw.Summary)) raw.Summary = ExtractTriviaSummary(field);
                    declsBySymbol[sym] = raw;
                }
            }

            foreach (var prop in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(prop) is not IPropertySymbol sym) continue;
                if (!sym.IsStatic || sym.DeclaredAccessibility != Accessibility.Public) continue;
                if (sym.Type is not INamedTypeSymbol named || !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, contentFlowDef))
                    continue;
                ExpressionSyntax init = prop.Initializer?.Value ?? prop.ExpressionBody?.Expression;
                var raw = BuildDecl(sym, named, init, model, rel, prop.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
                raw.Summary = MarkdownFormat.Summary(sym);
                if (string.IsNullOrEmpty(raw.Summary)) raw.Summary = ExtractTriviaSummary(prop);
                declsBySymbol[sym] = raw;
            }
        }

        // Resolve aliases transitively.
        string ResolveShortId(RawFlowDecl decl, int depth = 0)
        {
            if (depth > 8) return null;
            if (!string.IsNullOrEmpty(decl.ShortId)) return decl.ShortId;
            if (decl.AliasTarget != null && declsBySymbol.TryGetValue(decl.AliasTarget, out var target))
                return ResolveShortId(target, depth + 1);
            return null;
        }

        var symbolToShortId = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
        var byShortId = new Dictionary<string, FlowInfo>(StringComparer.Ordinal);
        var groupedDecls = new Dictionary<string, List<RawFlowDecl>>(StringComparer.Ordinal);
        var warnings = new List<string>();

        foreach (var decl in declsBySymbol.Values)
        {
            string shortId = ResolveShortId(decl);
            if (string.IsNullOrEmpty(shortId))
            {
                warnings.Add($"Unresolved flow ID for {decl.DisplayName} ({decl.File}:{decl.Line}).");
                continue;
            }
            symbolToShortId[decl.Symbol] = shortId;
            if (!groupedDecls.TryGetValue(shortId, out var list))
                groupedDecls[shortId] = list = new List<RawFlowDecl>();
            list.Add(decl);
        }

        foreach (var (shortId, list) in groupedDecls.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            // Prefer BuiltInFlows.<Name> as primary symbol when aliased (most ergonomic entry for mod authors), else the non-alias original.
            var ordered = list
                .OrderByDescending(d => d.DisplayName.StartsWith("BuiltInFlows.", StringComparison.Ordinal))
                .ThenBy(d => d.AliasTarget != null ? 1 : 0)
                .ThenBy(d => d.DisplayName, StringComparer.Ordinal)
                .ToList();
            var primary = ordered[0];
            var origin = list.FirstOrDefault(d => d.AliasTarget == null) ?? primary;
            var elemType = InferElementType(primary.WriterType, primary.ResultType);
            string summary = ordered.Select(d => d.Summary).FirstOrDefault(s => !string.IsNullOrEmpty(s))
                ?? FirstNonEmpty(MarkdownFormat.Summary(elemType), MarkdownFormat.Summary(primary.ResultType), MarkdownFormat.Summary(primary.WriterType));
            var info = new FlowInfo
            {
                ShortId = shortId,
                PrimarySymbol = primary.DisplayName,
                PrimaryMember = primary.Symbol,
                WriterType = primary.WriterType,
                ResultType = primary.ResultType,
                ElementType = elemType,
                DeclaredFile = origin.File,
                DeclaredLine = origin.Line,
                Summary = summary
            };
            for (int i = 1; i < ordered.Count; i++)
                info.Aliases.Add(ordered[i].DisplayName);
            byShortId[shortId] = info;
        }

        // 2. Scan Define(...) / DefineDefinitions(...) / DefineOrdered(...) sites and explicit .After(...) / .Before(...) edges.
        var helperMethodToFlow = new Dictionary<IMethodSymbol, string>(SymbolEqualityComparer.Default);
        var pendingBefore = new List<(string Flow, string BeforeTarget)>();

        string TryFlowArg(ExpressionSyntax expr, SemanticModel model)
        {
            if (expr == null) return null;
            var sym = model.GetSymbolInfo(expr).Symbol;
            if (sym != null && symbolToShortId.TryGetValue(sym, out var id)) return id;
            return null;
        }

        foreach (var tree in trees)
        {
            var model = ModelOf(tree);
            var root = tree.GetRoot();
            string rel = Path.GetRelativePath(repoRoot, tree.FilePath).Replace('\\', '/');
            bool isBuiltIn = rel.Equals("src/gameplay/registration/BuiltInFlows.cs", StringComparison.OrdinalIgnoreCase);

            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string name = MethodNameOf(inv.Expression);
                if (name is not ("Define" or "DefineDefinitions" or "DefineOrdered" or "Add" or "Definitions"))
                    continue;
                if (inv.ArgumentList.Arguments.Count == 0) continue;
                string flowId = TryFlowArg(inv.ArgumentList.Arguments[0].Expression, model);
                if (flowId == null || !byShortId.TryGetValue(flowId, out var info)) continue;

                // Ensure receiver looks like RegistrationPlan or local helper in BuiltInFlows.Define.
                bool valid = isBuiltIn && name is "Add" or "Definitions";
                if (!valid && inv.Expression is MemberAccessExpressionSyntax ma)
                {
                    var recv = model.GetTypeInfo(ma.Expression).Type;
                    if (recv != null && recv.Name is "RegistrationPlan" or "FlowSchedule")
                        valid = true;
                }
                if (!valid) continue;

                int line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                bool currentIsBuiltIn = string.Equals(info.DefineFile, "src/gameplay/registration/BuiltInFlows.cs", StringComparison.OrdinalIgnoreCase);
                if (info.DefineFile == null || (currentIsBuiltIn && !isBuiltIn))
                {
                    info.DefineFile = rel;
                    info.DefineLine = line;
                }

                var enclosing = model.GetEnclosingSymbol(inv.SpanStart) as IMethodSymbol;
                if (enclosing != null && enclosing.MethodKind == MethodKind.Ordinary && !isBuiltIn)
                    helperMethodToFlow[enclosing] = flowId;

                // Walk fluent chaining: .After(x) / .Before(y).
                SyntaxNode cursor = inv;
                while (cursor.Parent is MemberAccessExpressionSyntax parentMa &&
                       parentMa.Expression == cursor &&
                       parentMa.Parent is InvocationExpressionSyntax chainInv)
                {
                    string chainName = parentMa.Name.Identifier.ValueText;
                    if (chainInv.ArgumentList.Arguments.Count > 0)
                    {
                        foreach (var arg in chainInv.ArgumentList.Arguments)
                        {
                            string other = TryFlowArg(arg.Expression, model);
                            if (other == null) continue;
                            if (chainName == "After") info.ExplicitAfter.Add(other);
                            else if (chainName == "Before") pendingBefore.Add((flowId, other));
                        }
                    }
                    cursor = chainInv;
                }
            }
        }

        foreach (var (flow, beforeTarget) in pendingBefore)
            if (byShortId.TryGetValue(beforeTarget, out var targetInfo))
                targetInfo.ExplicitAfter.Add(flow);

        // 3. Extract sequential phase order inside BuiltInFlows.Define(RegistrationPlan, ...).
        var builtInTree = trees.FirstOrDefault(t =>
            Path.GetRelativePath(repoRoot, t.FilePath).Replace('\\', '/')
                .Equals("src/gameplay/registration/BuiltInFlows.cs", StringComparison.OrdinalIgnoreCase));
        if (builtInTree != null)
        {
            var model = ModelOf(builtInTree);
            int seq = 0;
            var defineMethod = builtInTree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.ValueText == "Define" && m.ParameterList.Parameters.Count == 3 &&
                    m.ParameterList.Parameters[0].Type?.ToString().Contains("RegistrationPlan", StringComparison.Ordinal) == true);
            if (defineMethod?.Body != null)
            {
                foreach (var stmt in defineMethod.Body.Statements)
                {
                    if (stmt is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax inv }) continue;
                    string name = MethodNameOf(inv.Expression);
                    string matchedFlow = null;
                    if (name is "Add" or "Definitions" && inv.ArgumentList.Arguments.Count > 0)
                    {
                        matchedFlow = TryFlowArg(inv.ArgumentList.Arguments[0].Expression, model);
                    }
                    else if (name == "InSequence" && inv.ArgumentList.Arguments.Count == 1 &&
                             inv.ArgumentList.Arguments[0].Expression is InvocationExpressionSyntax inner)
                    {
                        string innerName = MethodNameOf(inner.Expression);
                        if (innerName is "Define" or "DefineDefinitions" or "DefineOrdered" && inner.ArgumentList.Arguments.Count > 0)
                            matchedFlow = TryFlowArg(inner.ArgumentList.Arguments[0].Expression, model);
                        else if (model.GetSymbolInfo(inner).Symbol is IMethodSymbol helper && helperMethodToFlow.TryGetValue(helper, out var helperFlow))
                            matchedFlow = helperFlow;
                    }
                    if (matchedFlow != null && byShortId.TryGetValue(matchedFlow, out var info) && !info.SequenceOrder.HasValue)
                        info.SequenceOrder = ++seq;
                }
            }
        }

        // 4. Assign each flow to its 9-domain functional bucket.
        var flows = byShortId.Values.ToList();
        var byBucket = new Dictionary<string, List<FlowInfo>>(StringComparer.Ordinal);
        foreach (var flow in flows)
        {
            string typePath = MarkdownFormat.RelPath(repoRoot, flow.ElementType ?? flow.ResultType ?? flow.WriterType);
            flow.BucketKey = domains.ResolveBucket(flow.ShortId, flow.DefineFile ?? flow.DeclaredFile, typePath, out bool unmapped);
            flow.Unmapped = unmapped;
            if (unmapped)
                warnings.Add($"Flow '{flow.ShortId}' ({flow.PrimarySymbol}) fell back to 'foundation'; add an entry in domain-map.json.");
            if (!byBucket.TryGetValue(flow.BucketKey, out var list))
                byBucket[flow.BucketKey] = list = new List<FlowInfo>();
            list.Add(flow);
        }

        foreach (var list in byBucket.Values)
        {
            list.Sort((a, b) =>
            {
                int sa = a.SequenceOrder ?? int.MaxValue;
                int sb = b.SequenceOrder ?? int.MaxValue;
                int cmp = sa.CompareTo(sb);
                return cmp != 0 ? cmp : string.Compare(a.ShortId, b.ShortId, StringComparison.Ordinal);
            });
        }

        // 5. Render hub page web/reference/flows/index.md.
        int aliasCount = flows.Sum(f => f.Aliases.Count);
        var hub = new StringBuilder();
        hub.AppendLine("# 注册流索引");
        hub.AppendLine();
        string flowSummary = aliasCount > 0
            ? MarkdownFormat.Tip($"{flows.Count} 个去重注册流", $"另含 {aliasCount} 个兼容别名，类型均为 ContentFlow<TWriter, TResult>")
            : MarkdownFormat.Tip($"{flows.Count} 个去重注册流", "类型均为 ContentFlow<TWriter, TResult>");
        hub.AppendLine($"游戏版本 **`{gameVersion}`** 提供 **{flowSummary}**，按 **9 大功能域及子板块** 分页索引。每个注册流代表启动期的一个阶段：通过 `plan.OnRegister` 提交新定义，通过 `plan.OnPostRegister` 修改已有定义，阶段结束后目录冻结为只读结果。");
        hub.AppendLine();
        hub.AppendLine("```csharp");
        hub.AppendLine("public override void ConfigureRegistration(RegistrationPlan plan)");
        hub.AppendLine("{");
        hub.AppendLine("    plan.OnRegister(BuiltInFlows.Items, items => { /* 注册新物品 */ });");
        hub.AppendLine("    plan.OnPostRegister(BuiltInFlows.Items, items => { /* 修改已有物品 */ });");
        hub.AppendLine("}");
        hub.AppendLine("```");
        hub.AppendLine();
        hub.AppendLine("首次接触注册机制建议先阅读 [注册你的第一件物品](/guide/getting-started/first-item) 与 [架构与生命周期速览](/guide/architecture)。");
        hub.AppendLine();
        hub.AppendLine("## 按功能域导航");
        hub.AppendLine();
        hub.AppendLine("| 功能域 / 子板块 | 流数量 | 说明 |");
        hub.AppendLine("| :--- | ---: | :--- |");
        foreach (var domain in domains.Domains)
        {
            int rootCount = byBucket.TryGetValue(domain.Id, out var rootList) ? rootList.Count : 0;
            int totalDomain = rootCount + domain.Subdomains.Sum(s => byBucket.TryGetValue(domain.Id + "/" + s.Id, out var sl) ? sl.Count : 0);
            string domainTitle = rootCount > 0
                ? $"[**{domain.Title}**]({DomainCatalog.BucketToLink(domain.Id)})"
                : $"**{MarkdownFormat.Tip(domain.Title, $"域标识：{domain.Id}")}**";
            string domainCountText = rootCount > 0 && domain.Subdomains.Count > 0
                ? MarkdownFormat.Tip(rootCount.ToString(), $"域共 {totalDomain} 个注册流")
                : totalDomain.ToString();
            hub.AppendLine($"| {domainTitle} | {domainCountText} | {MarkdownFormat.EscapeInlineText(domain.Summary)} |");
            foreach (var sub in domain.Subdomains)
            {
                string key = domain.Id + "/" + sub.Id;
                int count = byBucket.TryGetValue(key, out var subList) ? subList.Count : 0;
                string label = count > 0
                    ? $"└─ [{sub.Title}]({DomainCatalog.BucketToLink(key)})"
                    : $"└─ {MarkdownFormat.Tip(sub.Title, $"子板块标识：{key}")}";
                string countText = count > 0 ? count.ToString() : MarkdownFormat.Tip("0", "当前版本暂无独立注册流");
                hub.AppendLine($"| {label} | {countText} | {MarkdownFormat.EscapeInlineText(sub.Summary)} |");
            }
        }

        var aliased = flows.Where(f => f.Aliases.Count > 0).OrderBy(f => f.ShortId, StringComparer.Ordinal).ToList();
        if (aliased.Count > 0)
        {
            hub.AppendLine();
            hub.AppendLine("## 别名对照");
            hub.AppendLine();
            hub.AppendLine("| 主符号 | 别名 | 流 ID | 所属子板块 |");
            hub.AppendLine("| :--- | :--- | :--- | :--- |");
            foreach (var f in aliased)
            {
                string aliases = string.Join("、", f.Aliases.Select(MarkdownFormat.Code));
                hub.AppendLine($"| {MarkdownFormat.Code(f.PrimarySymbol)} | {aliases} | {MarkdownFormat.Code(f.FullId)} | [{domains.BucketDisplayTitle(f.BucketKey)}]({DomainCatalog.BucketToLink(f.BucketKey)}#{f.ShortId}) |");
            }
        }

        hub.AppendLine();
        hub.AppendLine("## 完整执行顺序总览");
        hub.AppendLine();
        hub.AppendLine("<details>");
        hub.AppendLine($"<summary>展开全部 {flows.Count} 个注册流（按 <code>BuiltInFlows.Define</code> 顺序排列，独立约束流列于末尾）</summary>");
        hub.AppendLine();
        hub.AppendLine("| 顺序 | 流符号 | 流 ID | 所属子板块 | 显式前置 |");
        hub.AppendLine("| ---: | :--- | :--- | :--- | :--- |");
        foreach (var f in flows
            .OrderBy(f => f.SequenceOrder ?? int.MaxValue)
            .ThenBy(f => f.ShortId, StringComparer.Ordinal))
        {
            string seqText = f.SequenceOrder.HasValue ? f.SequenceOrder.Value.ToString() : "约束";
            string prereqs = f.ExplicitAfter.Count == 0
                ? "—"
                : string.Join(", ", f.ExplicitAfter.Select(p => byShortId.TryGetValue(p, out var pf) ? $"[{pf.PrimarySymbol}]({DomainCatalog.BucketToLink(pf.BucketKey)}#{pf.ShortId})" : MarkdownFormat.Code(p)));
            hub.AppendLine($"| {seqText} | [{MarkdownFormat.Code(f.PrimarySymbol)}]({DomainCatalog.BucketToLink(f.BucketKey)}#{f.ShortId}) | {MarkdownFormat.Code(f.FullId)} | {domains.BucketDisplayTitle(f.BucketKey)} | {prereqs} |");
        }
        hub.AppendLine();
        hub.AppendLine("</details>");
        output.AddMarkdown("web/reference/flows/index.md", hub.ToString());

        // 6. Render each non-empty bucket page & assemble VitePress sidebar.
        var sidebarItems = new List<SidebarItem>
        {
            new() { Text = "总览与导航", Link = "/reference/flows/" }
        };

        foreach (var domain in domains.Domains)
        {
            var children = new List<SidebarItem>();
            if (byBucket.TryGetValue(domain.Id, out var rootFlows) && rootFlows.Count > 0)
            {
                RenderBucketPage(domain.Id, domain, null, rootFlows, byShortId, domains, publicApiKeys, output);
                if (domain.Subdomains.Count == 0)
                {
                    sidebarItems.Add(new SidebarItem { Text = $"{domain.Title} ({rootFlows.Count})", Link = DomainCatalog.BucketToLink(domain.Id) });
                    continue;
                }
                children.Add(new SidebarItem { Text = $"底座 ({rootFlows.Count})", Link = DomainCatalog.BucketToLink(domain.Id) });
            }
            foreach (var sub in domain.Subdomains)
            {
                string key = domain.Id + "/" + sub.Id;
                if (!byBucket.TryGetValue(key, out var subFlows) || subFlows.Count == 0) continue;
                RenderBucketPage(key, domain, sub, subFlows, byShortId, domains, publicApiKeys, output);
                children.Add(new SidebarItem { Text = $"{sub.Title} ({subFlows.Count})", Link = DomainCatalog.BucketToLink(key) });
            }
            if (children.Count > 0)
            {
                sidebarItems.Add(new SidebarItem
                {
                    Text = domain.Title,
                    Collapsed = true,
                    Items = children
                });
            }
        }

        var group = new SidebarGroup { Text = "注册流（Flows）", Collapsed = false, Items = sidebarItems };
        return (flows, group, warnings);
    }

    private static void RenderBucketPage(
        string bucketKey,
        DomainSpec domain,
        SubdomainSpec sub,
        List<FlowInfo> flows,
        IReadOnlyDictionary<string, FlowInfo> allFlows,
        DomainCatalog domains,
        IReadOnlySet<string> publicApiKeys,
        OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        string heading = sub == null ? domain.Title : $"{domain.Title} / {sub.Title}";
        sb.AppendLine($"# {heading}");
        sb.AppendLine();
        string overview = sub != null
            ? (!string.IsNullOrWhiteSpace(sub.Overview) ? sub.Overview : sub.Summary)
            : (!string.IsNullOrWhiteSpace(domain.Overview) ? domain.Overview : domain.Summary);
        sb.AppendLine(overview);
        sb.AppendLine();
        var whenToUse = sub != null ? sub.WhenToUse : domain.WhenToUse;
        if (whenToUse != null && whenToUse.Count > 0)
        {
            sb.AppendLine("## 常见扩展场景");
            sb.AppendLine();
            foreach (var item in whenToUse)
                sb.AppendLine($"- {item}");
            sb.AppendLine();
        }
        string guideLink = sub != null ? sub.GuideLink : domain.GuideLink;
        string guideTitle = sub != null ? sub.GuideTitle : domain.GuideTitle;
        if (!string.IsNullOrWhiteSpace(guideLink))
        {
            sb.AppendLine("::: tip 设计说明与使用示例");
            sb.AppendLine($"深入原理与代码示例请参考 [{(string.IsNullOrWhiteSpace(guideTitle) ? heading + "指南" : guideTitle)}]({guideLink})；首次接入注册流可先看 [起步教程](/guide/getting-started/first-item)。");
            sb.AppendLine(":::");
            sb.AppendLine();
        }

        var crossLinks = sub?.CrossLinks ?? new List<CrossLinkSpec>();
        var siblingSubLinks = sub == null
            ? domain.Subdomains.Select(s => (Key: domain.Id + "/" + s.Id, Title: s.Title))
                .Where(s => allFlows.Values.Any(f => f.BucketKey == s.Key)).ToList()
            : new List<(string Key, string Title)>();

        if (crossLinks.Count > 0 || siblingSubLinks.Count > 0)
        {
            var links = new List<string>();
            foreach (var cl in crossLinks) links.Add($"[{cl.Text}]({cl.Link})");
            foreach (var sl in siblingSubLinks) links.Add($"子板块：[{sl.Title}]({DomainCatalog.BucketToLink(sl.Key)})");
            sb.AppendLine($"> 相关索引：{string.Join(" · ", links)}");
            sb.AppendLine();
        }

        // Local Mermaid diagram when flows have internal order or explicit prerequisites.
        var inBucket = new HashSet<string>(flows.Select(f => f.ShortId), StringComparer.Ordinal);
        var edges = new List<(string From, string To, bool Dashed)>();
        var externalNodes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var f in flows)
        {
            foreach (var pre in f.ExplicitAfter)
            {
                edges.Add((pre, f.ShortId, !inBucket.Contains(pre)));
                if (!inBucket.Contains(pre)) externalNodes.Add(pre);
            }
        }
        var sequential = flows.Where(f => f.SequenceOrder.HasValue).ToList();
        for (int i = 1; i < sequential.Count; i++)
        {
            string a = sequential[i - 1].ShortId;
            string b = sequential[i].ShortId;
            if (!edges.Any(e => e.From == a && e.To == b))
                edges.Add((a, b, false));
        }

        if (edges.Count > 0 && flows.Count <= 16)
        {
            sb.AppendLine("```mermaid");
            sb.AppendLine("flowchart LR");
            foreach (var ext in externalNodes)
            {
                string label = allFlows.TryGetValue(ext, out var ef) ? ef.PrimarySymbol : ext;
                sb.AppendLine($"  {MarkdownFormat.MermaidId(ext)}[\"{MarkdownFormat.MermaidLabel(label)} (外部)\"]");
            }
            foreach (var f in flows)
            {
                string seqPrefix = f.SequenceOrder.HasValue ? $"#{f.SequenceOrder.Value} " : "";
                sb.AppendLine($"  {MarkdownFormat.MermaidId(f.ShortId)}[\"{MarkdownFormat.MermaidLabel(seqPrefix + f.PrimarySymbol)}\"]");
            }
            foreach (var (from, to, dashed) in edges)
                sb.AppendLine($"  {MarkdownFormat.MermaidId(from)} {(dashed ? "-.->" : "-->")} {MarkdownFormat.MermaidId(to)}");
            sb.AppendLine("```");
            sb.AppendLine();
        }

        sb.AppendLine($"## 注册流列表（{flows.Count}）");
        sb.AppendLine();
        sb.AppendLine("| 顺序 | 流符号（代码引用） | 流 ID | `Define` 来源 | 写入器 `TWriter` | 发布结果 `TResult` | 显式前置 | 说明 |");
        sb.AppendLine("| ---: | :--- | :--- | :--- | :--- | :--- | :--- | :--- |");
        foreach (var f in flows)
        {
            string seqText = f.SequenceOrder.HasValue ? f.SequenceOrder.Value.ToString() : "约束";
            string srcFile = f.DefineFile ?? f.DeclaredFile;
            int srcLine = f.DefineFile != null ? f.DefineLine : f.DeclaredLine;
            string srcLabel = string.IsNullOrEmpty(srcFile)
                ? "—"
                : $"`{Path.GetFileName(srcFile)}:{srcLine}`<br><small>{domains.ResolveSourceDomainLabel(srcFile)}</small>";
            string prereq = f.ExplicitAfter.Count == 0
                ? "—"
                : string.Join("<br>", f.ExplicitAfter.Select(p =>
                    allFlows.TryGetValue(p, out var pf)
                        ? $"[`{pf.PrimarySymbol}`]({DomainCatalog.BucketToLink(pf.BucketKey)}#{pf.ShortId})"
                        : MarkdownFormat.Code(p)));
            string aliasNote = f.Aliases.Count > 0
                ? $" *(别名：{string.Join("、", f.Aliases.Select(MarkdownFormat.Code))})*"
                : string.Empty;
            string summary = string.IsNullOrEmpty(f.Summary) ? "—" : MarkdownFormat.EscapeInlineText(f.Summary);
            sb.AppendLine($"| {seqText} | <a id=\"{f.ShortId}\"></a>{MarkdownFormat.Code(f.PrimarySymbol)}{aliasNote} | {MarkdownFormat.Code(f.FullId)} | {srcLabel} | {LinkType(f.WriterType, publicApiKeys)} | {LinkType(f.ResultType, publicApiKeys)} | {prereq} | {summary} |");
        }

        output.AddMarkdown("web/reference/flows/" + DomainCatalog.BucketToRelPath(bucketKey), sb.ToString());
    }

    internal static string LinkType(ITypeSymbol type, IReadOnlySet<string> publicApiKeys)
    {
        if (type == null) return "—";
        if (type is INamedTypeSymbol named && named.IsGenericType)
        {
            string outer = LinkSingle(named.OriginalDefinition, named.Name, publicApiKeys);
            string args = string.Join(", ", named.TypeArguments.Select(a => LinkType(a, publicApiKeys)));
            return $"{outer}&lt;{args}&gt;";
        }
        return LinkSingle(type, MarkdownFormat.ShortType(type), publicApiKeys);
    }

    private static string LinkSingle(ITypeSymbol symbol, string display, IReadOnlySet<string> publicApiKeys)
    {
        string key = symbol.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (publicApiKeys.Contains(key))
        {
            string ns = symbol.ContainingNamespace?.IsGlobalNamespace == false ? symbol.ContainingNamespace.ToDisplayString() : string.Empty;
            string anchor = MarkdownFormat.TypeAnchor(symbol);
            return $"[`{display}`](/reference/api/{MarkdownFormat.NamespaceSlug(ns)}#{anchor})";
        }
        return MarkdownFormat.Code(display);
    }

    private static RawFlowDecl BuildDecl(ISymbol sym, INamedTypeSymbol flowType, ExpressionSyntax init, SemanticModel model, string rel, int line)
    {
        var raw = new RawFlowDecl
        {
            Symbol = sym,
            DisplayName = $"{sym.ContainingType.Name}.{sym.Name}",
            WriterType = flowType.TypeArguments[0],
            ResultType = flowType.TypeArguments[1],
            File = rel,
            Line = line
        };
        if (init != null)
        {
            var refSym = model.GetSymbolInfo(init).Symbol;
            if (refSym is IFieldSymbol or IPropertySymbol)
            {
                raw.AliasTarget = refSym;
            }
            else if (init is BaseObjectCreationExpressionSyntax creation && creation.ArgumentList?.Arguments.Count == 1)
            {
                raw.ShortId = ExtractFlowId(creation.ArgumentList.Arguments[0].Expression, model);
            }
        }
        return raw;
    }

    private static string ExtractFlowId(ExpressionSyntax expr, SemanticModel model)
    {
        if (expr is InvocationExpressionSyntax inv)
        {
            string name = MethodNameOf(inv.Expression);
            if (name is "Id" or "Parse" && inv.ArgumentList.Arguments.Count == 1)
            {
                var cv = model.GetConstantValue(inv.ArgumentList.Arguments[0].Expression);
                if (cv.HasValue && cv.Value is string s) return NormalizeShortId(s);
            }
        }
        else if (expr is BaseObjectCreationExpressionSyntax creation && creation.ArgumentList?.Arguments.Count == 3)
        {
            var cv = model.GetConstantValue(creation.ArgumentList.Arguments[2].Expression);
            if (cv.HasValue && cv.Value is string s) return NormalizeShortId(s);
        }
        else
        {
            var direct = model.GetConstantValue(expr);
            if (direct.HasValue && direct.Value is string s) return NormalizeShortId(s);
        }
        return null;
    }

    private static string NormalizeShortId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        int slash = raw.LastIndexOf('/');
        return (slash >= 0 ? raw.Substring(slash + 1) : raw).Trim().ToLowerInvariant();
    }

    private static ITypeSymbol InferElementType(ITypeSymbol writer, ITypeSymbol result)
    {
        if (writer is INamedTypeSymbol wn && wn.IsGenericType && wn.Name is "DefinitionWriter" or "GeneWriter")
            return wn.TypeArguments[0];
        if (result is INamedTypeSymbol rn && rn.IsGenericType)
        {
            if (rn.Name is "PublishedDefinitions" or "IReadOnlyList" or "IReadOnlyCollection")
                return rn.TypeArguments[0];
            if (rn.Name == "IReadOnlyDictionary" && rn.TypeArguments.Length == 2)
                return rn.TypeArguments[1];
        }
        return null;
    }

    private static string MethodNameOf(ExpressionSyntax expr) => expr switch
    {
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        SimpleNameSyntax sn => sn.Identifier.ValueText,
        _ => null
    };

    private static string ExtractTriviaSummary(SyntaxNode node)
    {
        // Fallback when DocumentationMode wasn't attached directly on symbol.
        return string.Empty;
    }

    private static string FirstNonEmpty(params string[] candidates) =>
        candidates.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;
}

internal sealed class SidebarGroup
{
    public string Text { get; set; }
    public bool Collapsed { get; set; }
    public List<SidebarItem> Items { get; set; } = new();
}

internal sealed class SidebarItem
{
    public string Text { get; set; }
    public string Link { get; set; }
    public bool? Collapsed { get; set; }
    public List<SidebarItem> Items { get; set; }
}
