using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.DocGen;

internal static class CatalogExtractor
{
    public sealed record CatalogCounts(
        int Items,
        int Categories,
        int Chemicals,
        int Customers,
        int Perks,
        int Scenarios,
        int Difficulties,
        int PlayerProperties,
        int Factions,
        int Scenes,
        int NetworkUpgrades,
        int NightServices,
        int PhoneContacts,
        int PhoneServices,
        int OutsideDestinations);

    public static (CatalogCounts Counts, SidebarGroup Sidebar) Generate(
        string gameVersion,
        IReadOnlySet<string> publicApiKeys,
        OutputSet output)
    {
        using var bus = new EventBus(e => throw e);
        var items = new ItemRegistry();
        var content = new ContentRegistration(items, bus);
        content.Load(new ContentMod[] { new BaseGameContent(ProbablyOverhaul.Unity.MainMenuContent.ConfigureScenes) });

        var allItems = items.Definitions.OrderBy(d => d.Id.FullId, StringComparer.Ordinal).ToList();
        var allCategories = new List<ItemCategoryDefinition>(content.Categories.Count);
        for (int i = 0; i < content.Categories.Count; i++) allCategories.Add(content.Categories.At(i));
        allCategories.Sort((a, b) => string.Compare(a.Id.FullId, b.Id.FullId, StringComparison.Ordinal));
        var allChemicals = new List<Chemical>(content.Chemicals.Count);
        for (int i = 0; i < content.Chemicals.Count; i++) allChemicals.Add(content.Chemicals.GetAt(i));
        allChemicals.Sort((a, b) => string.Compare(a.Id.FullId, b.Id.FullId, StringComparison.Ordinal));
        var allCustomers = content.Shop.Customers.OrderBy(c => c.Id.FullId, StringComparer.Ordinal).ToList();
        var allPerks = content.Perks.Definitions.OrderBy(p => p.Id.FullId, StringComparer.Ordinal).ToList();
        var allScenarios = content.NewGame.Scenarios.OrderBy(s => s.Id.FullId, StringComparer.Ordinal).ToList();
        var allDifficulties = content.NewGame.Difficulties.OrderBy(d => d.Id.FullId, StringComparer.Ordinal).ToList();
        var allFactions = content.Shop.Factions.OrderBy(f => f.Id.FullId, StringComparer.Ordinal).ToList();
        var allScenes = content.Scenes.Definitions.OrderBy(s => s.Id.FullId, StringComparer.Ordinal).ToList();
        var propCount = content.PlayerProperties.Count;

        var worldSummary = RenderShopServicesAndScenes(content, allScenes, output);
        var counts = new CatalogCounts(
            allItems.Count,
            allCategories.Count,
            allChemicals.Count,
            allCustomers.Count,
            allPerks.Count,
            allScenarios.Count,
            allDifficulties.Count,
            propCount,
            allFactions.Count,
            allScenes.Count,
            worldSummary.Network,
            worldSummary.Night,
            worldSummary.Contacts,
            worldSummary.Services,
            worldSummary.Destinations);

        RenderHub(gameVersion, counts, worldSummary, output);
        RenderItems(allItems, allCategories, content.ItemFactory, publicApiKeys, output);
        RenderCategories(allCategories, allItems, output);
        RenderChemicals(allChemicals, content.Chemistry, output);
        RenderCustomers(allCustomers, output);
        RenderPlayerAndRun(allScenarios, allDifficulties, allPerks, allFactions, content.PlayerProperties, output);

        var sidebar = new SidebarGroup
        {
            Text = "内置目录（RID）",
            Collapsed = false,
            Items = new List<SidebarItem>
            {
                new() { Text = "目录总览", Link = "/reference/catalog/" },
                new() { Text = $"物品 ({counts.Items})", Link = "/reference/catalog/items" },
                new() { Text = $"物品分类 ({counts.Categories})", Link = "/reference/catalog/categories" },
                new() { Text = $"化学品与反应 ({counts.Chemicals})", Link = "/reference/catalog/chemicals" },
                new() { Text = $"顾客与访客 ({counts.Customers})", Link = "/reference/catalog/customers" },
                new() { Text = "开局、难度、特性与属性", Link = "/reference/catalog/player-and-run" },
                new() { Text = "网络、服务、外出与场景", Link = "/reference/catalog/world-and-services" }
            }
        };
        return (counts, sidebar);
    }

    private static void RenderHub(string gameVersion, CatalogCounts c, (int Total, string Detail, int Network, int Night, int Contacts, int Services, int Destinations) world, OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 内置内容目录");
        sb.AppendLine();
        string prefixTip = MarkdownFormat.Tip("ps::", "内置来源 probablystolen:: 的简写形式");
        sb.AppendLine($"以下清单从 `BaseGameContent` 离线加载生成，对应基线 **`{gameVersion}`**，可通过右上角搜索按 RID 或英文默认名检索。内置条目前缀统一写作 {prefixTip}。");
        sb.AppendLine();
        sb.AppendLine("| 目录 | 数量 | 说明 |");
        sb.AppendLine("| :--- | ---: | :--- |");
        sb.AppendLine($"| [物品](/reference/catalog/items) | {c.Items} | 简写 RID、默认名、占格、基础价值、分类与公开挂载能力 |");
        sb.AppendLine($"| [物品分类](/reference/catalog/categories) | {c.Categories} | 内置分类 ID 及归属物品计数 |");
        sb.AppendLine($"| [化学品与反应](/reference/catalog/chemicals) | {c.Chemicals} | 化学品 ID、相变温度、默认粒径与扫描属性 |");
        sb.AppendLine($"| [顾客与访客](/reference/catalog/customers) | {c.Customers} | 顾客 ID、默认名、再访间隔与邀请或次要标记 |");
        int runTotal = c.Scenarios + c.Difficulties + c.Perks + c.PlayerProperties + c.Factions;
        string runDetail = $"开局 {c.Scenarios} · 难度 {c.Difficulties} · 特性 {c.Perks} · 玩家属性 {c.PlayerProperties} · 派系 {c.Factions}";
        sb.AppendLine($"| [开局、难度、特性与属性](/reference/catalog/player-and-run) | {MarkdownFormat.Tip(runTotal.ToString(), runDetail)} | {runDetail} |");
        sb.AppendLine($"| [网络、服务、外出与场景](/reference/catalog/world-and-services) | {MarkdownFormat.Tip(world.Total.ToString(), world.Detail)} | {world.Detail} |");
        output.AddMarkdown("web/reference/catalog/index.md", sb.ToString());
    }

    private static void RenderItems(List<ItemDefinition> allItems, List<ItemCategoryDefinition> allCategories, IItemFactory factory, IReadOnlySet<string> publicApiKeys, OutputSet output)
    {
        var capPalette = new Dictionary<string, (int Index, string Name, string Link)>(StringComparer.Ordinal);
        var capList = new List<(string Name, string Link)>();
        var rawRows = new List<(string Id, string Name, string Size, object Price, string[] Cats, int[] Caps, string Group)>(allItems.Count);
        foreach (var def in allItems)
        {
            string size = "—";
            var capIndices = new List<int>();
            try
            {
                using var probe = factory.Create(def);
                if (probe.Shape?.Grid != null)
                    size = $"{probe.Shape.Grid.Width}×{probe.Shape.Grid.Height}";
                var capTypes = probe.Components.Contracts
                    .Select(kv => kv.Key)
                    .Where(t => t.IsPublic && t.FullName != "ProbablyOverhaul.Items.IItemShape")
                    .Distinct()
                    .OrderBy(t => t.Name, StringComparer.Ordinal);
                foreach (var t in capTypes)
                {
                    var (name, link) = DescribeRuntimeType(t, publicApiKeys);
                    string paletteKey = name + "|" + (link ?? "");
                    if (!capPalette.TryGetValue(paletteKey, out var entry))
                    {
                        entry = (capList.Count, name, link);
                        capPalette[paletteKey] = entry;
                        capList.Add((name, link));
                    }
                    capIndices.Add(entry.Index);
                }
            }
            catch
            {
                size = "动态";
            }
            string[] cats = def.Categories
                .Select(c => c.Id.Id)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            string group = cats.Length > 0 ? cats[0] : "uncategorized";
            rawRows.Add((ShortRid(def.Id), def.DefaultName ?? string.Empty, size, def.DefaultUnitValue, cats, capIndices.ToArray(), group));
        }

        // Re-index capabilities alphabetically so dropdown options are ordered cleanly.
        var sortedCaps = capList
            .Select((c, oldIndex) => (c.Name, c.Link, OldIndex: oldIndex))
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
        var remap = new int[sortedCaps.Count];
        for (int newIdx = 0; newIdx < sortedCaps.Count; newIdx++)
            remap[sortedCaps[newIdx].OldIndex] = newIdx;

        var usedCategories = rawRows
            .SelectMany(r => r.Cats)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        var orderedItems = rawRows
            .OrderBy(r => r.Group, StringComparer.Ordinal)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(r => new
            {
                id = r.Id,
                name = r.Name,
                size = r.Size,
                price = r.Price,
                cats = r.Cats,
                caps = r.Caps.Select(i => remap[i]).OrderBy(i => i).ToArray()
            })
            .ToList();

        var payload = new
        {
            categories = usedCategories,
            capabilities = sortedCaps.Select(c => new { name = c.Name, link = c.Link }).ToList(),
            items = orderedItems
        };
        var jsonOptions = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        output.AddRaw("web/.vitepress/catalog-items.generated.json", JsonSerializer.Serialize(payload, jsonOptions));

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# 内置物品 · {allItems.Count}");
        sb.AppendLine();
        string capTip = MarkdownFormat.Tip("公开能力", "离线调用 ItemFactory.Create(def) 读取的公开契约键，已省略所有物品共有的 IItemShape");
        sb.AppendLine($"按首个字母序分类排列，支持按简写 RID、默认名、分类或{capTip}实时筛选；点击分类标签可直接按该分类过滤。");
        sb.AppendLine();
        sb.AppendLine("<ItemCatalogTable />");
        output.AddMarkdown("web/reference/catalog/items.md", sb.ToString());
    }

    private static void RenderCategories(List<ItemCategoryDefinition> categories, List<ItemDefinition> items, OutputSet output)
    {
        var counts = new Dictionary<ResourceId, int>();
        foreach (var item in items)
            foreach (var cat in item.Categories)
                counts[cat.Id] = counts.TryGetValue(cat.Id, out int n) ? n + 1 : 1;

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# 物品分类 · {categories.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索分类 RID...\">");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 归属物品数 | 提示栏显示 |");
        sb.AppendLine("| :--- | ---: | :---: |");
        foreach (var cat in categories)
        {
            counts.TryGetValue(cat.Id, out int count);
            sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(cat.Id))} | {count} | {(cat.ShowInTooltip ? "是" : "否")} |");
        }
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");
        output.AddMarkdown("web/reference/catalog/categories.md", sb.ToString());
    }

    private static void RenderChemicals(List<Chemical> chemicals, ChemicalScheduler scheduler, OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# 化学品与反应 · {chemicals.Count}");
        sb.AppendLine();
        sb.AppendLine("## 化学品");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索化学品 RID 或色值...\">");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 沸点 | 冰点 | 默认粒径 | 欣快度 | 毒性 | 颜色 |");
        sb.AppendLine("| :--- | ---: | ---: | ---: | ---: | ---: | :---: |");
        foreach (var c in chemicals)
        {
            string bp = c.BoilingPoint.HasValue ? c.BoilingPoint.Value.ToString("G", CultureInfo.InvariantCulture) : "—";
            string fp = c.FreezingPoint.HasValue ? c.FreezingPoint.Value.ToString("G", CultureInfo.InvariantCulture) : "—";
            string ps = c.ParticleSize.HasValue ? c.ParticleSize.Value.ToString(CultureInfo.InvariantCulture) : "—";
            string eu = c.Euphoria != 0 ? c.Euphoria.ToString("G", CultureInfo.InvariantCulture) : "0";
            string tx = c.Toxicity != 0 ? c.Toxicity.ToString("G", CultureInfo.InvariantCulture) : "0";
            string hex = $"`#{c.ColorRgb:X6}`";
            sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(c.Id))} | {bp} | {fp} | {ps} | {eu} | {tx} | {hex} |");
        }
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");
        if (scheduler.RecipeCount > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"## 化学反应 · {scheduler.RecipeCount}");
            sb.AppendLine();
            sb.AppendLine("<TableFilter placeholder=\"搜索反应 RID 或参与物质...\">");
            sb.AppendLine();
            sb.AppendLine("| 顺序 | 简写 RID | 参与物质 |");
            sb.AppendLine("| ---: | :--- | :--- |");
            var recipes = new List<ChemicalRecipe>(scheduler.RecipeCount);
            for (int i = 0; i < scheduler.RecipeCount; i++) recipes.Add(scheduler.GetRecipeAt(i));
            foreach (var r in recipes.OrderBy(r => r.Order).ThenBy(r => r.Id.FullId, StringComparer.Ordinal))
            {
                string inputs = r.EntryComponents == null || r.EntryComponents.Count == 0
                    ? "—"
                    : string.Join(", ", r.EntryComponents.Select(e => MarkdownFormat.Code(e.Id.Id)));
                sb.AppendLine($"| {r.Order} | {MarkdownFormat.Code(ShortRid(r.Id))} | {inputs} |");
            }
            sb.AppendLine();
            sb.AppendLine("</TableFilter>");
        }
        output.AddMarkdown("web/reference/catalog/chemicals.md", sb.ToString());
    }

    private static void RenderCustomers(List<Shop.CustomerDefinition> customers, OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine("aside: false");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# 顾客与访客 · {customers.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索顾客 RID 或名称...\">");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 内部名称 | 再访间隔（天） | 需邀请 | 次要访客 |");
        sb.AppendLine("| :--- | :--- | ---: | :---: | :---: |");
        foreach (var c in customers)
            sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(c.Id))} | {MarkdownFormat.Cell(c.Name)} | {c.RevisitDays} | {(c.RequiresInvitation ? "是" : "否")} | {(c.IsMinorVisitor ? "是" : "否")} |");
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");
        output.AddMarkdown("web/reference/catalog/customers.md", sb.ToString());
    }

    private static void RenderPlayerAndRun(
        List<NewGame.StartingScenarioDefinition> scenarios,
        List<NewGame.DifficultyDefinition> difficulties,
        List<Perks.PerkDefinition> perks,
        List<Players.FactionDefinition> factions,
        Players.PlayerPropertyRegistry props,
        OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 开局、难度、特性与玩家属性");
        sb.AppendLine();
        sb.AppendLine($"## 开局剧本（{scenarios.Count}）");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 来源 |");
        sb.AppendLine("| :--- | :--- |");
        foreach (var s in scenarios) sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(s.Id))} | `{s.Id.Source}` |");

        sb.AppendLine();
        sb.AppendLine($"## 难度预设（{difficulties.Count}）");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 来源 |");
        sb.AppendLine("| :--- | :--- |");
        foreach (var d in difficulties) sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(d.Id))} | `{d.Id.Source}` |");

        sb.AppendLine();
        sb.AppendLine($"## 特性 / Perk · {perks.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索特性 RID...\">");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 来源 |");
        sb.AppendLine("| :--- | :--- |");
        foreach (var p in perks) sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(p.Id))} | `{p.Id.Source}` |");
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");

        sb.AppendLine();
        sb.AppendLine($"## 派系 · {factions.Count}");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 声望档数 |");
        sb.AppendLine("| :--- | ---: |");
        foreach (var f in factions) sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(f.Id))} | {f.Ranks?.Count ?? 0} |");

        sb.AppendLine();
        sb.AppendLine($"## 玩家属性键 · {props.Count}");
        sb.AppendLine();
        sb.AppendLine("<TableFilter placeholder=\"搜索玩家属性 RID 或类型...\">");
        sb.AppendLine();
        sb.AppendLine("| 简写 RID | 值类型 | 持久化 |");
        sb.AppendLine("| :--- | :--- | :---: |");
        var propRows = new List<(string Rid, string TypeName, bool Persistent)>(props.Count);
        for (int i = 0; i < props.Count; i++)
        {
            var def = props[i];
            var defType = def.GetType();
            var valueType = defType.IsGenericType ? defType.GetGenericArguments()[0] : defType;
            var codec = defType.GetProperty("Codec", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(def);
            propRows.Add((ShortRid(def.Id), FriendlyClrName(valueType), codec != null));
        }
        foreach (var (rid, typeName, persistent) in propRows.OrderBy(r => r.Rid, StringComparer.Ordinal))
            sb.AppendLine($"| {MarkdownFormat.Code(rid)} | {MarkdownFormat.Code(typeName)} | {(persistent ? "是" : "否")} |");
        sb.AppendLine();
        sb.AppendLine("</TableFilter>");

        output.AddMarkdown("web/reference/catalog/player-and-run.md", sb.ToString());
    }

    private static (int Total, string Detail, int Network, int Night, int Contacts, int Services, int Destinations) RenderShopServicesAndScenes(ContentRegistration content, List<Scenes.SceneDefinition> scenes, OutputSet output)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 网络升级、服务、外出与场景");
        sb.AppendLine();
        var network = content.Results.Get(BuiltInFlows.NetworkUpgrades).Select(n => n.Id).ToList();
        var night = content.Results.Get(BuiltInFlows.NightServices).Select(n => n.Id).ToList();
        var contacts = content.Shop.PhoneContacts.Select(p => p.Id).ToList();
        var services = content.Shop.PhoneServices.Select(p => p.Id).ToList();
        var destinations = content.Shop.OutsideDestinations.Select(d => d.Id).ToList();
        AppendIdList(sb, "场景", scenes.Select(s => s.Id), "当前分支暂无内置场景。");
        AppendIdList(sb, "网络升级", network, "当前分支暂无内置网络升级。");
        AppendIdList(sb, "夜间服务", night, "当前分支暂无内置夜间服务。");
        AppendIdList(sb, "电话联系人", contacts, "当前分支暂无内置电话联系人。");
        AppendIdList(sb, "电话服务", services, "该注册流供外部 Mod 扩展，内置内容默认无注册条目；原版号码位于上方的电话联系人列表。");
        AppendIdList(sb, "外出目的地", destinations, "当前分支暂无内置外出目的地。");
        output.AddMarkdown("web/reference/catalog/world-and-services.md", sb.ToString());
        int total = scenes.Count + network.Count + night.Count + contacts.Count + services.Count + destinations.Count;
        string detail = $"场景 {scenes.Count} · 网络升级 {network.Count} · 夜间服务 {night.Count} · 电话联系人 {contacts.Count} · 电话服务 {services.Count} · 外出目的地 {destinations.Count}";
        return (total, detail, network.Count, night.Count, contacts.Count, services.Count, destinations.Count);
    }

    private static void AppendIdList(StringBuilder sb, string title, IEnumerable<ResourceId> ids, string emptyNote)
    {
        var sorted = ids.OrderBy(id => id.FullId, StringComparer.Ordinal).ToList();
        sb.AppendLine($"## {title} · {sorted.Count}");
        sb.AppendLine();
        if (sorted.Count == 0)
        {
            sb.AppendLine(emptyNote);
            sb.AppendLine();
            return;
        }
        bool filterable = sorted.Count >= 12;
        if (filterable)
        {
            sb.AppendLine($"<TableFilter placeholder=\"搜索{title} RID...\">");
            sb.AppendLine();
        }
        sb.AppendLine("| 简写 RID |");
        sb.AppendLine("| :--- |");
        foreach (var id in sorted) sb.AppendLine($"| {MarkdownFormat.Code(ShortRid(id))} |");
        if (filterable)
        {
            sb.AppendLine();
            sb.AppendLine("</TableFilter>");
        }
        sb.AppendLine();
    }

    private static string ShortRid(ResourceId id) =>
        id.Source == ResourceId.VanillaSource ? $"ps::{id.Kind}/{id.Id}" : id.FullId;

    private static (string Name, string Link) DescribeRuntimeType(Type type, IReadOnlySet<string> publicApiKeys)
    {
        string rawName = type.IsGenericType ? type.Name.Substring(0, type.Name.IndexOf('`')) : type.Name;
        string fullKey = "global::" + (type.IsGenericType ? type.GetGenericTypeDefinition().FullName : type.FullName)?.Replace('+', '.');
        if (publicApiKeys.Contains(fullKey))
        {
            string slug = MarkdownFormat.NamespaceSlug(type.Namespace ?? string.Empty);
            string anchor = MarkdownFormat.TypeAnchor(type);
            return (rawName, $"/reference/api/{slug}#{anchor}");
        }
        return (rawName, null);
    }

    private static string FriendlyClrName(Type t)
    {
        if (t == typeof(int)) return "int";
        if (t == typeof(long)) return "long";
        if (t == typeof(bool)) return "bool";
        if (t == typeof(float)) return "float";
        if (t == typeof(double)) return "double";
        if (t == typeof(decimal)) return "decimal";
        if (t == typeof(string)) return "string";
        if (t.IsGenericType)
        {
            string stem = t.Name.Substring(0, t.Name.IndexOf('`'));
            return $"{stem}<{string.Join(", ", t.GetGenericArguments().Select(FriendlyClrName))}>";
        }
        return t.Name;
    }
}
