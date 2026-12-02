using System;
using System.Reflection;
using System.Runtime.Serialization;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using NativeItem = global::GameItem;

internal static class ToolUse
{
    private const string Water = "CURRENT_PART_WATER", Temp = "CONTAINER_TEMP_TAG";
    internal static readonly ResourceId Id = new("sampler-import", "item", "sampler");
    private static readonly ResourceId ReceiverId = new("sampler-import", "item", "receiver");
    private static int created, released, executed;
    private static (bool, bool, bool) categoryBaseline;

    private sealed class Sampler : NativeItem
    {
        internal Sampler() : base("sampler")
        {
            created++;
            shape = new GridShapeBuilder(1, 1).SetDataFill(1);
            modifiedShape = shape.Clone();
            state.EnableTag("LIQUID_CONTAINER_TAG").EnableTag("IS_OWNED_TAG");
            state.GetTag("LIQUID_CONTAINER_CAPACITY").Enable().SetInt(1000);
            state.GetTag(Temp).Enable().SetDouble(20);
            var cachedWater = state.GetTag(Water).Enable().SetInt(200);
            PrivateToolTags.Initialize(state);
            modifiedState = state.Clone();
            mayThisTargetItemFunc = (_, b) => b.IsTag("LIQUID_CONTAINER_TAG");
            canThisTargetItemFunc = (_, b) => !b.IsTag("SAMPLING_DISABLED") && GetTagReadonly(Water).GetInt() >= 100;
            // Capture the real source object just as an old item factory can do.
            onThisTargetItemFunc = (a, b) =>
            {
                if (!ReferenceEquals(a, this)) throw new Exception("Wrong source instance");
                executed++;
                int before = GetTagReadonly(Water).GetInt();
                if (!ReferenceEquals(cachedWater, state.GetTag(Water))) throw new Exception("Factory tag was replaced");
                cachedWater.valueInt = before - 100;
                int removed = before - GetTagReadonly(Water).GetInt();
                b.ModifyTag(Water, tag => tag.valueInt += removed);
                b.ModifyTag(Temp, tag => tag.SetDouble(35));
                PrivateToolTags.Use(a);
            };
        }
        public override void Validate() { }
        public override void Destroy() { released++; }
    }

    private static NativeItem Receiver()
    {
        var item = new Sampler();
        item.mayThisTargetItemFunc = item.canThisTargetItemFunc = null;
        item.onThisTargetItemFunc = null;
        item.mayItemTargetThisFunc = item.canItemTargetThisFunc = (s, t) => s.IsTag("LIQUID_CONTAINER_TAG");
        item.onItemTargetThisFunc = (s, t) => t.ModifyTag(Temp, tag => tag.SetDouble(s.GetTagReadonly(Temp).GetDouble()));
        return item;
    }

    internal sealed class Import : ContentMod
    {
        internal Import() : base("sampler-import") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Items, items =>
            {
                items.Register(VanillaItemRegistration.Import(items, Id.Id));
                items.Register(VanillaItemRegistration.Import(items, ReceiverId.Id));
                items.Register(VanillaItemRegistration.Import(items, CategoryUse.ToolId));
            });
    }

    internal static (int Source, int Destination, double Temperature) Baseline()
    {
        // REV13 GameMaster.InRaid returns false. Initialise its singleton as at game startup without a renderer.
        typeof(GameMaster).GetProperty(nameof(GameMaster.current)).GetSetMethod(true)
            .Invoke(null, new[] { FormatterServices.GetUninitializedObject(typeof(GameMaster)) });
        var directory = (ModItemDirectory)FormatterServices.GetUninitializedObject(typeof(ModItemDirectory));
        int notifications = 0, before = created;
        bool accepted = false;
        Func<NativeItem> samplerFactory = () => new Sampler();
        void Register(ModItemDirectory live)
        {
            notifications++;
            accepted = ReferenceEquals(live, directory) &&
                live.Add(Id.Id, samplerFactory) && live.Set(ReceiverId.Id, Receiver) &&
                live.Add("withdrawn_sample", Receiver) && live.Remove("withdrawn_sample");
        }
        ModHook.OnModItemDirectoryInit += Register;
        try
        {
            // Execute REV13's Directory.Awake -> InitDirectory -> ModHook dispatcher.
            typeof(Directory<NativeItem>).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(directory, null);
        }
        finally { ModHook.OnModItemDirectoryInit -= Register; }
        var keys = DirectoryMaster.GetIdentifierList<NativeItem>(nameof(ModItemDirectory));
        if (notifications != 1 || !accepted || created != before || !keys.Contains(Id.Id) ||
            !keys.Contains(ReceiverId.Id) || keys.Contains("withdrawn_sample"))
            throw new Exception("REV13 directory must fire once and register surviving factories without constructing items.");
        if (!VanillaItemCatalog.TryGetNativeFactory(Id.Id, out var captured) ||
            !ReferenceEquals(captured, samplerFactory) ||
            VanillaItemCatalog.TryGetNativeFactory("withdrawn_sample", out _) || created != before)
            throw new Exception("Factory lookup must expose the original delegate without invoking it.");
        var first = captured();
        var second = captured();
        if (created != before + 2 || ReferenceEquals(first, second) ||
            first.onThisTargetItemFunc == null || second.onThisTargetItemFunc == null ||
            ReferenceEquals(first.onThisTargetItemFunc, second.onThisTargetItemFunc))
            throw new Exception("Invoking the registered factory must create distinct tools with their own callbacks.");
        first.Destroy();
        second.Destroy();
        var a = directory.Create(Id.Id);
        categoryBaseline = CategoryUse.Baseline(directory);
        var b = directory.Create(Id.Id);
        b.ModifyTag(Water, tag => tag.SetInt(0));
        if (!a.MayTarget(b) || !a.CanTarget(b)) throw new Exception("Native predicates");
        a.onThisTargetItemFunc(a, b);
        PrivateToolTags.ReadNativeSave(a);
        var result = (a.GetTagReadonly(Water).GetInt(), b.GetTagReadonly(Water).GetInt(), b.GetTagReadonly(Temp).GetDouble());
        var receiver = directory.Create(ReceiverId.Id);
        receiver.onItemTargetThisFunc(b, receiver);
        if (receiver.GetTagReadonly(Temp).GetDouble() != result.Item3) throw new Exception("Native receiving delegate");
        a.Destroy(); b.Destroy(); receiver.Destroy();
        return result;
    }

    internal static void Check(ContentRegistration content, VanillaItemTargets views, Player player,
        (int Source, int Destination, double Temperature) expected)
    {
        var factory = content.ItemFactory;
        using var shop = new ShopSession(player, factory);
        CategoryUse.Check(content, views, shop, categoryBaseline);
        using var tool = factory.Create(Id);
        using var bottle = factory.Create(ResourceId.Parse("ps::item/bottled_water"));
        var a = tool.Get<ILiquidContainer>();
        var b = bottle.Get<ILiquidContainer>();
        var water = a.Contents.Catalog.Get(ResourceId.Parse("ps::chemical/water"));
        var modWater = a.Contents.Catalog.Get(ResourceId.Parse("addon::chemical/water"));
        b.SetContents(new GameLiquid(a.Contents.Catalog, 20, new[] { new ChemicalAmount(modWater, 17) }));
        if (!shop.Storage.Place(tool, 0, 0) || !shop.Storage.Place(bottle, 3, 0)) throw new Exception("Shop setup");
        int count = executed;
        if (!tool.Get<IItemTargetTool>().CanUseOn(bottle) || executed != count ||
            !shop.TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 3, 0) || executed != count + 1 ||
            a.Contents.GetAmount(water) != expected.Source || b.Contents.GetAmount(water) != expected.Destination ||
            b.Contents.Temperature != expected.Temperature || b.Contents.GetAmount(modWater) != 17)
            throw new Exception("Normal shop drop differs from the native item delegate");
        using var restored = factory.Restore(factory.SaveToString(tool));
        if (restored.Get<ILiquidContainer>().Contents.GetAmount(water) != expected.Source) throw new Exception("Restored source");
        PrivateToolTags.Check(factory, views, tool, bottle, restored);
        restored.Destroy();
        using var receiver = factory.Create(ReceiverId);
        if (!shop.Storage.Place(receiver, 7, 0) || receiver.TryGet<IItemTargetTool>(out _) ||
            !shop.TryDropOn(ShopArea.Storage, 3, 0, ShopArea.Storage, 7, 0) ||
            receiver.Get<ILiquidContainer>().Contents.Temperature != expected.Temperature)
            throw new Exception("Receiver-side onItemTargetThisFunc");

        var limit = bottle.Get<ILiquidCapacity>().Microlitres;
        if (views.TryEdit(tool, bottle, (s, t) =>
            { ItemPinHelper.SetPinned(s,true); s.state.GetTag(Water).valueInt = 0; t.state.GetTag(Water).SetInt(limit + 1); }) ||
            InventoryOrganization.IsPinned(tool) ||
            a.Contents.GetAmount(water) != expected.Source || b.Contents.GetAmount(water) != expected.Destination)
            throw new Exception("Rejected target must preserve both samples");
        try
        {
            views.TryEdit(tool, bottle, (s, _) => { s.state.GetTag(Water).SetInt(0); throw new FormatException(); });
            throw new Exception("Callback error lost");
        }
        catch (FormatException) { }
        if (!views.TryGet(tool, out var retained) || retained.GetTagReadonly(Water).GetInt() != expected.Source ||
            a.Contents.GetAmount(water) != expected.Source) throw new Exception("Aborted callback leaked its edit");
        if (views.TryEdit(tool, bottle, (s, _) => s.state.dict.Remove(Water)) ||
            retained.GetTagReadonly(Water).GetInt() != expected.Source) throw new Exception("Restore discarded native slot");
        if (!views.TryEdit(tool,bottle,(s,t) => { ItemPinHelper.SetPinned(s,true); t.ModifyTag(Temp, tag => tag.SetDouble(42)); }) ||
            !InventoryOrganization.IsPinned(tool) || b.Contents.Temperature != 42) throw new Exception("Combined category and liquid commit");
        receiver.Destroy();
        tool.Destroy();
        if (created != released) throw new Exception("Native source lifetime");
    }
}
