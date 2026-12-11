using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProbablyOverhaul.DocGen;

internal static class HostExtractor
{
    private sealed record HostTarget(string Slug, string Title, string FullName, string ScopeDescription);

    private static readonly HostTarget[] Hosts =
    {
        new("game-run", "GameRun（单局运行宿主）", "ProbablyOverhaul.NewGame.GameRun", "贯穿整局游戏存档；容纳开局配置、难度、日历与全局运行组件。"),
        new("player", "Player（玩家宿主）", "ProbablyOverhaul.Players.Player", "绑定单个玩家实例；容纳类型化属性、特质、随身背包、外出与声望组件。"),
        new("shop-session", "ShopSession（店铺宿主）", "ProbablyOverhaul.Shop.ShopSession", "绑定单家店铺会话；容纳网格基础设施及各玩法挂载的店铺级服务组件。"),
        new("shop-visit", "ShopVisit（单次来访宿主）", "ProbablyOverhaul.Shop.ShopVisit", "绑定顾客单次进店来访；容纳对话、议价、易货、委托与治安等来访级组件。")
    };

    private static readonly (string FullName, string Note)[] PassiveItemInterfaces =
    {
        ("ProbablyOverhaul.Items.IItemInfoProvider", "由 `ItemInformation.Bind` 自动收集所有实现该接口的组件实例；无需为已有其他能力绑定的组件重复调用 `Add<IItemInfoProvider>`。"),
        ("ProbablyOverhaul.Items.IItemStateComponent", "由物品快照序列化管线自动读写，每个有状态组件通过唯一 `StateKey` 与 `SchemaVersion` 持久化。"),
        ("ProbablyOverhaul.Items.IItemContentBinding", "装配发布时自动回调 `BindContent(FlowResults)`（不可与 `ISharableComponent` 混用）。"),
        ("ProbablyOverhaul.Items.IItemOwnedComponent", "装配完成后自动注入所属 `IGameItem Owner`。"),
        ("ProbablyOverhaul.Items.IItemComponentLifecycle", "自动接收 `OnCreated` / `OnDestroyed` 物品生命周期回调。"),
        ("ProbablyOverhaul.Items.IItemRuntimeLifecycle", "随物品进入/离开 `ItemRuntimeContext` 自动接收 `OnMount` / `OnUnmount`。"),
        ("ProbablyOverhaul.Runtime.IUpdatable", "物品挂载到运行时后自动参与主线程每帧更新。"),
        ("ProbablyOverhaul.Runtime.IFixedUpdatable", "物品挂载到运行时后自动参与固定步长更新。"),
        ("ProbablyOverhaul.Runtime.ILateUpdatable", "物品挂载到运行时后自动参与每帧后置更新。"),
        ("ProbablyOverhaul.Items.ISharableComponent", "声明组件无实例可变状态，可在多个同类物品实例间安全共享。"),
        ("ProbablyOverhaul.Items.IStatelessComponent", "显式标记无持久化状态（与 `IItemStateComponent` 互斥）。"),
        ("ProbablyOverhaul.Items.IDynamicItemShape", "随 `Add<IItemShape>(...)` 自动同步绑定到 `IDynamicItemShape` 槽位。")
    };

    private sealed class BindingRecord
    {
        public INamedTypeSymbol Contract;
        public SortedSet<string> Implementations = new(StringComparer.Ordinal);
        public SortedSet<string> Sources = new(StringComparer.Ordinal);
        public int SiteCount;
    }

    public static SidebarGroup Generate(
        string repoRoot,
        Compilation compilation,
        IReadOnlyList<SyntaxTree> trees,
        DomainCatalog domains,
        IReadOnlySet<string> publicApiKeys,
        OutputSet output)
    {
        var iComponent = compilation.GetTypeByMetadataName("ProbablyOverhaul.Components.IComponent");
        var iItemWindow = compilation.GetTypeByMetadataName("ProbablyOverhaul.Shop.IItemWindow");
        var hostRecords = Hosts.ToDictionary(h => h.FullName, _ => new Dictionary<string, BindingRecord>(StringComparer.Ordinal), StringComparer.Ordinal);
        var itemRecords = new Dictionary<string, BindingRecord>(StringComparer.Ordinal);

        void Record(Dictionary<string, BindingRecord> map, INamedTypeSymbol contract, ITypeSymbol impl, string rel, int line)
        {
            if (contract == null || contract.TypeKind is TypeKind.TypeParameter or TypeKind.Error) return;
            string key = contract.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (!map.TryGetValue(key, out var rec))
                map[key] = rec = new BindingRecord { Contract = contract.OriginalDefinition };
            rec.SiteCount++;
            rec.Sources.Add($"{domains.ResolveSourceDomainLabel(rel)} · `{Path.GetFileName(rel)}:{line}`");
            if (impl != null && impl.TypeKind is not (TypeKind.TypeParameter or TypeKind.Error or TypeKind.Interface))
                rec.Implementations.Add(MarkdownFormat.ShortType(impl));
        }

        foreach (var tree in trees)
        {
            var model = compilation.GetSemanticModel(tree);
            string rel = Path.GetRelativePath(repoRoot, tree.FilePath).Replace('\\', '/');
            foreach (var inv in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var (nameSyntax, receiver) = inv.Expression switch
                {
                    MemberAccessExpressionSyntax ma => (ma.Name, ma.Expression),
                    MemberBindingExpressionSyntax mb when inv.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault() is { } cond => (mb.Name, cond.Expression),
                    SimpleNameSyntax sn => (sn, (ExpressionSyntax)null),
                    _ => (null, null)
                };
                if (nameSyntax == null) continue;
                string methodName = nameSyntax.Identifier.ValueText;
                int line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

                if (methodName is "SetWindowBuilder" or "SetContentWindowBuilder" or "SetTargetWindowBuilder" && iItemWindow != null)
                {
                    Record(itemRecords, iItemWindow, null, rel, line);
                    continue;
                }
                if (methodName is not ("Add" or "Set" or "SetSharedComponent")) continue;

                var receiverType = receiver == null
                    ? model.GetEnclosingSymbol(inv.SpanStart)?.ContainingType
                    : model.GetTypeInfo(receiver).Type as INamedTypeSymbol;
                if (receiverType == null) continue;

                INamedTypeSymbol contract = null;
                if (nameSyntax is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Count == 1)
                    contract = model.GetTypeInfo(generic.TypeArgumentList.Arguments[0]).Type as INamedTypeSymbol;
                else if (model.GetSymbolInfo(inv).Symbol is IMethodSymbol sym && sym.TypeArguments.Length == 1)
                    contract = sym.TypeArguments[0] as INamedTypeSymbol;
                if (contract == null || !Implements(contract, iComponent)) continue;

                ExpressionSyntax valueArg = methodName == "SetSharedComponent" && inv.ArgumentList.Arguments.Count >= 2
                    ? inv.ArgumentList.Arguments[1].Expression
                    : inv.ArgumentList.Arguments.Count >= 1
                        ? inv.ArgumentList.Arguments[0].Expression
                        : null;
                var implType = valueArg != null ? model.GetTypeInfo(valueArg).Type : null;

                if (HasTypeOrBase(receiverType, "ProbablyOverhaul.Items.ItemBuilder") ||
                    HasTypeOrBase(receiverType, "ProbablyOverhaul.Items.SharedItemComponents") ||
                    HasTypeOrBase(receiverType, "ProbablyOverhaul.Content.ItemWriter"))
                {
                    Record(itemRecords, contract, implType, rel, line);
                    continue;
                }

                foreach (var host in Hosts)
                {
                    if (HasTypeOrBase(receiverType, host.FullName))
                    {
                        Record(hostRecords[host.FullName], contract, implType, rel, line);
                        break;
                    }
                }
            }
        }

        // Hub page.
        var hub = new StringBuilder();
        hub.AppendLine("# 宿主与物品能力索引");
        hub.AppendLine();
        hub.AppendLine("运行时宿主与物品均采用**精确契约匹配**。以下表格由 Roslyn 直接扫描 `src/` 中的挂载调用生成，并标注挂载来源。");
        hub.AppendLine();
        hub.AppendLine("| 宿主 | 公开挂载契约数 | 内部契约数 | 作用域说明 |");
        hub.AppendLine("| :--- | ---: | ---: | :--- |");
        var sidebarItems = new List<SidebarItem> { new() { Text = "宿主概览", Link = "/reference/hosts/" } };

        foreach (var host in Hosts)
        {
            var recs = hostRecords[host.FullName].Values.ToList();
            int pubCount = recs.Count(r => IsPubliclyAccessible(r.Contract));
            int intCount = recs.Count - pubCount;
            hub.AppendLine($"| [{host.Title}](/reference/hosts/{host.Slug}) | {pubCount} | {intCount} | {host.ScopeDescription} |");
            RenderHostPage(host, recs, publicApiKeys, output);
            sidebarItems.Add(new SidebarItem { Text = $"{host.Title.Split('（')[0]} ({pubCount})", Link = $"/reference/hosts/{host.Slug}" });
        }

        var itemList = itemRecords.Values.ToList();
        int itemPubCount = itemList.Count(r => IsPubliclyAccessible(r.Contract));
        int itemIntCount = itemList.Count - itemPubCount;
        hub.AppendLine($"| [IGameItem（物品组件能力）](/reference/hosts/game-item) | {itemPubCount} | {itemIntCount} | 单个物品实例；同时支持显式能力契约与自动收集的被动钩子接口。 |");
        RenderItemPage(compilation, itemList, publicApiKeys, output);
        sidebarItems.Add(new SidebarItem { Text = $"IGameItem ({itemPubCount})", Link = "/reference/hosts/game-item" });

        output.AddMarkdown("web/reference/hosts/index.md", hub.ToString());
        return new SidebarGroup { Text = "宿主与能力（Hosts）", Collapsed = false, Items = sidebarItems };
    }

    private static void RenderHostPage(HostTarget host, List<BindingRecord> records, IReadOnlySet<string> publicApiKeys, OutputSet output)
    {
        var pub = records.Where(r => IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();
        var priv = records.Where(r => !IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# {host.Title}");
        sb.AppendLine();
        sb.AppendLine(host.ScopeDescription);
        sb.AppendLine();
        sb.AppendLine($"## 公开挂载契约 · {pub.Count}");
        sb.AppendLine();
        if (pub.Count == 0)
        {
            sb.AppendLine("当前分支未扫描到通过 `Set<T>` / `Add<T>` 静态挂载的公开组件契约。");
        }
        else if (pub.Count >= 12)
        {
            sb.AppendLine("<TableFilter placeholder=\"搜索契约、实现类型或来源文件...\">");
            sb.AppendLine();
            AppendTable(sb, pub, publicApiKeys, includeCount: false);
            sb.AppendLine();
            sb.AppendLine("</TableFilter>");
        }
        else
        {
            AppendTable(sb, pub, publicApiKeys, includeCount: false);
        }

        if (priv.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("<details>");
            sb.AppendLine($"<summary>内部挂载契约（{priv.Count}，<code>internal</code>，仅供仓内维护参考）</summary>");
            sb.AppendLine();
            AppendTable(sb, priv, publicApiKeys, includeCount: false);
            sb.AppendLine();
            sb.AppendLine("</details>");
        }
        output.AddMarkdown($"web/reference/hosts/{host.Slug}.md", sb.ToString());
    }

    private static void RenderItemPage(Compilation compilation, List<BindingRecord> records, IReadOnlySet<string> publicApiKeys, OutputSet output)
    {
        var passiveSet = new HashSet<string>(PassiveItemInterfaces.Select(p => p.FullName), StringComparer.Ordinal);
        var pub = records.Where(r => IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();
        var priv = records.Where(r => !IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("# IGameItem 物品组件能力");
        sb.AppendLine();
        string explicitTip = MarkdownFormat.Tip("显式能力契约", "经 ItemBuilder.Add<T>、Set<T> 或 ItemWriter.SetSharedComponent<T> 登记后，通过 item.TryGet<T>() 检索");
        sb.AppendLine($"物品组件分为两类：**{explicitTip}**与**被动钩子接口**。");
        sb.AppendLine();
        sb.AppendLine($"## 1. 需显式注册的公开能力契约 · {pub.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索物品能力契约、实现类型或来源文件...\">");
        sb.AppendLine();
        AppendTable(sb, pub, publicApiKeys, includeCount: true);
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");

        sb.AppendLine();
        sb.AppendLine("## 2. 自动收集的被动钩子与标记接口");
        sb.AppendLine();
        sb.AppendLine("| 接口 | 机制说明 | 源码摘要 |");
        sb.AppendLine("| :--- | :--- | :--- |");
        foreach (var (fullName, note) in PassiveItemInterfaces)
        {
            var sym = compilation.GetTypeByMetadataName(fullName);
            if (sym == null) continue;
            string linked = FlowExtractor.LinkType(sym, publicApiKeys);
            string summary = MarkdownFormat.EscapeInlineText(MarkdownFormat.Summary(sym));
            sb.AppendLine($"| {linked} | {note} | {summary} |");
        }

        if (priv.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("<details>");
            sb.AppendLine($"<summary>内部物品契约（{priv.Count}，<code>internal</code>，仅供仓内维护参考）</summary>");
            sb.AppendLine();
            AppendTable(sb, priv, publicApiKeys, includeCount: true);
            sb.AppendLine();
            sb.AppendLine("</details>");
        }
        output.AddMarkdown("web/reference/hosts/game-item.md", sb.ToString());
    }

    private static void AppendTable(StringBuilder sb, List<BindingRecord> records, IReadOnlySet<string> publicApiKeys, bool includeCount)
    {
        sb.AppendLine(includeCount
            ? "| 查询契约 | 挂载点数 | 常见实现类型 | 挂载来源（示例） | 说明 |"
            : "| 查询契约 | 实现类型 | 挂载来源（模块 · 文件） | 说明 |");
        sb.AppendLine(includeCount
            ? "| :--- | ---: | :--- | :--- | :--- |"
            : "| :--- | :--- | :--- | :--- |");
        foreach (var r in records)
        {
            string contract = FlowExtractor.LinkType(r.Contract, publicApiKeys);
            string impls = FormatSample(r.Implementations, 3, code: true);
            string sources = FormatSample(r.Sources, 3, code: false);
            string summary = MarkdownFormat.EscapeInlineText(MarkdownFormat.Summary(r.Contract));
            if (includeCount)
                sb.AppendLine($"| {contract} | {r.SiteCount} | {impls} | {sources} | {summary} |");
            else
                sb.AppendLine($"| {contract} | {impls} | {sources} | {summary} |");
        }
    }

    private static string FormatSample(SortedSet<string> values, int limit, bool code)
    {
        if (values.Count == 0) return "—";
        var shown = values.Take(limit).Select(v => code ? MarkdownFormat.Code(v) : v).ToList();
        if (values.Count > limit) shown.Add($"等共 {values.Count} 处");
        return string.Join("<br>", shown);
    }

    internal static bool IsPubliclyAccessible(INamedTypeSymbol symbol)
    {
        for (var cur = symbol; cur != null; cur = cur.ContainingType)
            if (cur.DeclaredAccessibility != Accessibility.Public)
                return false;
        return true;
    }

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol target) =>
        target != null && (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, target) ||
            type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, target)));

    private static bool HasTypeOrBase(INamedTypeSymbol type, string fullName)
    {
        for (var cur = type; cur != null; cur = cur.BaseType)
            if (cur.OriginalDefinition.ToDisplayString() == fullName) return true;
        return type.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() == fullName);
    }
}
