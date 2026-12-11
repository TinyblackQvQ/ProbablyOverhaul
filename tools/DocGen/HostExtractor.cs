using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProbablyOverhaul.DocGen;

internal static class HostExtractor
{
    private sealed record HostTarget(string Slug, string Title, string FullName, string ScopeDescription, string GuideNote, string Snippet);

    private static readonly HostTarget[] Hosts =
    {
        new(
            "game-run",
            "GameRun 单局运行宿主",
            "ProbablyOverhaul.NewGame.GameRun",
            "贯穿整局游戏存档；容纳开局配置、难度、日历与全局运行组件。",
            "需要跨天、跨店铺保存整局共享状态时挂在 `GameRun` 上。新建开局或读档时会重新创建 `GameRun` 实例，存档切换之间彼此隔离。",
            "if (run.TryGet<IMyGlobalState>(out var state))\n{\n    // 读取整局共享组件\n}"),
        new(
            "player",
            "Player 玩家宿主",
            "ProbablyOverhaul.Players.Player",
            "绑定单个玩家实例；容纳类型化属性、特质、随身背包、外出与声望组件。",
            "与单个玩家角色强绑定（属性键值、特性状态、背包与外出进度）的能力挂载在 `Player` 上。若只需存储单个标量数值或开关，优先注册类型化 `PlayerProperties`。",
            "var stamina = player.Get<IMyPlayerTracker>();\nint baseMoney = player.Get<PlayerProperties>().Get(myPropertyKey);"),
        new(
            "shop-session",
            "ShopSession 店铺宿主",
            "ProbablyOverhaul.Shop.ShopSession",
            "绑定单家店铺会话；容纳网格基础设施及各玩法挂载的店铺级服务组件。",
            "店铺经营期间的账单、安保、水源、订单板、调查记录等服务都在 `OnShopCreated` 回调中挂到 `ShopSession`。避免用静态字段保存店铺状态，挂在宿主上即可在读档与多店铺间自动隔离。",
            "plan.OnRegister(BuiltInFlows.Items, items =>\n{\n    items.OnShopCreated(shop => shop.Set<ISupplyLedger>(new ShopSupplyLedger()));\n});\n\n// 运行期读取\nif (shop.TryGet<ISupplyLedger>(out var ledger))\n    ledger.RecordRestock(1);"),
        new(
            "shop-visit",
            "ShopVisit 单次来访宿主",
            "ProbablyOverhaul.Shop.ShopVisit",
            "绑定顾客单次进店来访；容纳对话、议价、易货、委托与治安等来访级组件。",
            "`ShopVisit` 只在顾客这一次站到柜台前期间存活；议价轮次、临时报价、当次易货托盘或触发的对话状态挂在这里，顾客离开后会随来访实例一起回收。",
            "if (visit.TryGet<IMyNegotiationState>(out var negotiation))\n{\n    // 读取本次来访的上下文状态\n}")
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
                if (methodName is not ("Add" or "Set" or "SetScoped" or "SetSharedComponent")) continue;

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
        hub.AppendLine("# 宿主与物品能力");
        hub.AppendLine();
        hub.AppendLine("**宿主（Host）**是框架按生命周期作用域划分的轻量组件容器。框架把业务状态从核心类里拆出来，挂到对应作用域的宿主上：需要访问某项能力时按**精确契约匹配**调用 `Get<T>()` 或 `TryGet<T>()`，避免各模组互相耦合具体实现或往 `static` 全局变量塞数据。");
        hub.AppendLine();
        hub.AppendLine("```mermaid");
        hub.AppendLine("flowchart LR");
        hub.AppendLine("  Run[\"GameRun（整局存档）\"] --> Player[\"Player（玩家）\"]");
        hub.AppendLine("  Run --> Shop[\"ShopSession（店铺会话）\"]");
        hub.AppendLine("  Shop --> Visit[\"ShopVisit（单次来访）\"]");
        hub.AppendLine("  Player -.持有.-> Item[\"IGameItem（物品实例）\"]");
        hub.AppendLine("  Shop -.存放与陈列.-> Item");
        hub.AppendLine("  Visit -.携带.-> Item");
        hub.AppendLine("```");
        hub.AppendLine();
        hub.AppendLine("```csharp");
        hub.AppendLine("// 在店铺创建时挂载自定义服务");
        hub.AppendLine("items.OnShopCreated(shop => shop.Set<ISupplyLedger>(new ShopSupplyLedger()));");
        hub.AppendLine();
        hub.AppendLine("// 运行期按注册时的接口类型取出（精确匹配 typeof(T)）");
        hub.AppendLine("if (shop.TryGet<ISupplyLedger>(out var ledger))");
        hub.AppendLine("    ledger.RecordRestock(1);");
        hub.AppendLine("```");
        hub.AppendLine();
        hub.AppendLine("::: tip 完整示例");
        hub.AppendLine("分步教学与自定义组件写法见 [6. 宿主服务与事件协作](/guide/getting-started/events-and-hosts) 与 [4. 编写物品组件与存档状态](/guide/getting-started/components-and-state)。");
        hub.AppendLine(":::");
        hub.AppendLine();
        hub.AppendLine("## 按作用域查阅公开契约");
        hub.AppendLine();
        hub.AppendLine("| 宿主 | 公开契约数 | 作用域说明 |");
        hub.AppendLine("| :--- | ---: | :--- |");
        var sidebarItems = new List<SidebarItem> { new() { Text = "宿主概览", Link = "/reference/hosts/" } };

        foreach (var host in Hosts)
        {
            var recs = hostRecords[host.FullName].Values.ToList();
            int pubCount = recs.Count(r => IsPubliclyAccessible(r.Contract));
            hub.AppendLine($"| [{host.Title}](/reference/hosts/{host.Slug}) | {pubCount} | {host.ScopeDescription} |");
            RenderHostPage(host, recs, publicApiKeys, output);
            sidebarItems.Add(new SidebarItem { Text = $"{host.Title.Split(' ')[0]} ({pubCount})", Link = $"/reference/hosts/{host.Slug}" });
        }

        var itemList = itemRecords.Values.ToList();
        int itemPubCount = itemList.Count(r => IsPubliclyAccessible(r.Contract));
        hub.AppendLine($"| [IGameItem 物品组件能力](/reference/hosts/game-item) | {itemPubCount} | 单个物品实例；支持显式能力契约与自动收集的被动钩子接口。 |");
        RenderItemPage(compilation, itemList, publicApiKeys, output);
        sidebarItems.Add(new SidebarItem { Text = $"IGameItem ({itemPubCount})", Link = "/reference/hosts/game-item" });

        output.AddMarkdown("web/reference/hosts/index.md", hub.ToString());
        return new SidebarGroup { Text = "宿主与能力（Hosts）", Collapsed = false, Items = sidebarItems };
    }

    private static void RenderHostPage(HostTarget host, List<BindingRecord> records, IReadOnlySet<string> publicApiKeys, OutputSet output)
    {
        var pub = records.Where(r => IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# {host.Title}");
        sb.AppendLine();
        sb.AppendLine(host.ScopeDescription);
        sb.AppendLine();
        sb.AppendLine(host.GuideNote);
        sb.AppendLine();
        sb.AppendLine("```csharp");
        sb.AppendLine(host.Snippet);
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("完整挂载步骤见 [6. 宿主服务与事件协作](/guide/getting-started/events-and-hosts)。");
        sb.AppendLine();
        sb.AppendLine($"## 默认挂载的公开契约 · {pub.Count}");
        sb.AppendLine();
        if (pub.Count == 0)
        {
            sb.AppendLine("当前版本暂无默认挂载的公开组件契约。");
        }
        else if (pub.Count >= 12)
        {
            sb.AppendLine("<TableFilter placeholder=\"搜索契约、实现类型或所属模块...\">");
            sb.AppendLine();
            AppendTable(sb, pub, publicApiKeys, includeCount: false);
            sb.AppendLine();
            sb.AppendLine("</TableFilter>");
        }
        else
        {
            AppendTable(sb, pub, publicApiKeys, includeCount: false);
        }

        output.AddMarkdown($"web/reference/hosts/{host.Slug}.md", sb.ToString());
    }

    private static void RenderItemPage(Compilation compilation, List<BindingRecord> records, IReadOnlySet<string> publicApiKeys, OutputSet output)
    {
        var passiveSet = new HashSet<string>(PassiveItemInterfaces.Select(p => p.FullName), StringComparer.Ordinal);
        var pub = records.Where(r => IsPubliclyAccessible(r.Contract)).OrderBy(r => r.Contract.Name, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("# IGameItem 物品组件能力");
        sb.AppendLine();
        string explicitTip = MarkdownFormat.Tip("显式能力契约", "经 ItemBuilder.Add<T>、Set<T> 或 ItemWriter.SetSharedComponent<T> 登记后，通过 item.TryGet<T>() 检索");
        sb.AppendLine($"每件物品实例都是一个组合容器，其能力分为**{explicitTip}**与**被动钩子接口**两类。查询时必须使用登记时的准确接口类型。");
        sb.AppendLine();
        sb.AppendLine("```csharp");
        sb.AppendLine("// 在物品定义工厂中为每个实例挂载独立组件");
        sb.AppendLine("builder.Add<IRationCharge>(new FieldRationCharge(baseMaxCharges: 4, remainingText));");
        sb.AppendLine();
        sb.AppendLine("// 运行期按接口查询");
        sb.AppendLine("if (item.TryGet<IRationCharge>(out var charge))");
        sb.AppendLine("    charge.TryConsume();");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("从零编写带存档与提示栏的组件，请先看 [4. 编写物品组件与存档状态](/guide/getting-started/components-and-state)。");
        sb.AppendLine();
        sb.AppendLine($"## 1. 需显式注册的公开能力契约 · {pub.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索物品能力契约、实现类型或所属模块...\">");
        sb.AppendLine();
        AppendTable(sb, pub, publicApiKeys, includeCount: true);
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");

        sb.AppendLine();
        sb.AppendLine("## 2. 自动收集的被动钩子与标记接口");
        sb.AppendLine();
        sb.AppendLine("| 接口 | 机制说明 | 接口说明 |");
        sb.AppendLine("| :--- | :--- | :--- |");
        foreach (var (fullName, note) in PassiveItemInterfaces)
        {
            var sym = compilation.GetTypeByMetadataName(fullName);
            if (sym == null) continue;
            string linked = FlowExtractor.LinkType(sym, publicApiKeys);
            string summary = MarkdownFormat.EscapeInlineText(MarkdownFormat.Summary(sym));
            sb.AppendLine($"| {linked} | {note} | {summary} |");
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
