using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public readonly struct ModuleStats
{
    public int Performance { get; }
    public int Efficiency { get; }
    public int Quality { get; }
    public ModuleStats(int performance, int efficiency, int quality)
    { Performance = performance; Efficiency = efficiency; Quality = quality; }
    private static int Bounded(double value) => (int)Math.Clamp(value,int.MinValue,int.MaxValue);
    public ModuleStats Scale(float scale) => new(Bounded((double)Performance*scale),Bounded((double)Efficiency*scale),Bounded((double)Quality*scale));
    public static ModuleStats operator +(ModuleStats a, ModuleStats b) => new(Bounded((long)a.Performance+b.Performance),
        Bounded((long)a.Efficiency+b.Efficiency),Bounded((long)a.Quality+b.Quality));
    internal static ModuleStats FromBay(SlotStorage slots, SlotGrid bay)
    {
        ModuleStats stats = default;
        foreach (var placed in slots.Contents)
            if (bay.ContainsIndex(placed.OriginIndex) && placed.Item.TryGet<IMachineModule>(out var module)) stats += module.Contribution;
        return stats;
    }
    internal static ModuleStats Permanent(IGameItem item)
    {
        if (item.TryGet<IMachineModule>(out var generic)) return generic.BaseStats;
        if (item.TryGet<IHydroponicModule>(out var crop))
            return new((crop as IHydroponicPerformanceModule)?.PerformancePercent ?? 0, crop.EfficiencyPercent, 0);
        if (item.TryGet<Manufacturing.IPrinterModule>(out var printer)) return new(printer.SpeedPercent, printer.EfficiencyPercent, printer.QualityPercent);
        if (item.TryGet<Manufacturing.IFurnaceModule>(out var furnace)) return new(0, furnace.EfficiencyPercent, 0);
        if (item.TryGet<Agriculture.IPlantDnaModule>(out var dna)) return dna.Contribution;
        if (item.TryGet<Chemistry.ISolventRecovery>(out var solvent)) return solvent.Contribution;
        return item.TryGet<Shop.IAlarmTransmitter>(out var alarm) ? alarm.Contribution : default;
    }
    internal JArray Save() => new(Performance,Efficiency,Quality);
    internal static ModuleStats Read(JToken row) => new(row[0].Value<int>(),row[1].Value<int>(),row[2].Value<int>());
}

/// <summary>Randomize the shape and optional affixes of a freshly generated module.</summary>
public interface IModuleLootRoll : IItemComponent { void Roll(Random random, bool withAffixes); }

/// <summary>Common stats accepted by machines with a universal module bay.</summary>
public interface IMachineModule : IItemComponent
{
    ModuleStats BaseStats { get; }
    ModuleStats Contribution { get; }
}

/// <summary>Optional capability for setting a generated module's base stats before applying affixes.</summary>
public interface IConfigurableModuleStats : IItemComponent
{
    void SetBaseStats(ModuleStats stats);
}

/// <summary>Optional affix slots on a module instance. Use the registered ID in a drop initializer.</summary>
public interface IModuleAffixes : IItemComponent
{
    int Count { get; }
    ModuleAffixDefinition GetAffix(int index);
    bool TryAddAffix(ResourceId id);
}

/// <summary>A module jammed in its current machine can be freed with an extractor.</summary>
public interface IModuleFastening : IItemComponent { bool Stuck { get; set; } }
public interface IModuleNode : IItemComponent { }
/// <summary>The machine authorizes a breakdown product in its module bay, including during a locked job.</summary>
public interface IModuleBreakdownReceiver : ISlotStorageOwner
{
    /// <summary>On success take ownership of the product at the installed origin and detach the original.
    /// On rejection the original stays in place and the caller retains the product.</summary>
    bool TryReplaceModule(IGameItem installed, IGameItem product);
}

public interface IModuleOnUse : IItemComponent { void AfterMachineRun(ModuleRunContext run); }

/// <summary>The host applies the after-use effect to this installed instance only.</summary>
public readonly struct ModuleRunContext
{
    private readonly SlotStorage storage;
    private readonly IGameItem installed;
    internal ModuleRunContext(SlotStorage storage, IGameItem installed) { this.storage = storage; this.installed = installed; }

    /// <summary>Replace the module at its occupied origin if the running machine accepts its breakdown product.</summary>
    public bool TryReplaceWith(IItemFactory factory, ResourceId product)
    {
        if (storage?.Holder is not IModuleBreakdownReceiver bay || !storage.ContainsItem(installed)) return false;
        var replacement = factory.Create(product);
        bool accepted = false;
        try
        {
            if (replacement.Shape.Flip is { } mirror) mirror.Flipped = installed.Shape.Flip?.Flipped == true;
            accepted = bay.TryReplaceModule(installed, replacement);
            if (!accepted) return false;
            installed.Destroy();
            return true;
        }
        finally
        {
            if (!accepted && replacement.Components.InventoryHolder == null && replacement.Lifecycle == ItemLifecycle.Alive)
                replacement.Destroy();
        }
    }
}

public readonly struct ModuleLayout
{
    public bool Top { get; }
    public bool Left { get; }
    public IReadOnlyList<IGameItem> Neighbours { get; }
    internal ModuleLayout(IGameItem item)
    {
        Top = Left = false;
        Neighbours = Array.Empty<IGameItem>();
        var storage = item.Slots();
        if (storage?.GridOf(item) is not SlotGrid grid || !storage.TryGetPlacement(item,out var position)) return;
        var shape = item.Shape;
        int origin = position.OriginIndex - grid.Start;
        var neighbours = new List<IGameItem>();
        for (int y = 0; y < shape.Grid.GetHeight(shape.Rotation); y++)
            for (int x = 0; x < shape.Grid.GetWidth(shape.Rotation); x++)
            {
                if (!shape.Grid.Contains(x,y,shape.Rotation)) continue;
                int cx = origin % grid.Width + x, cy = origin / grid.Width + y;
                if (cx == 0) Left = true;
                if (cy == 0) Top = true;
                Visit(cx-1,cy); Visit(cx+1,cy); Visit(cx,cy-1); Visit(cx,cy+1);
            }
        Neighbours = neighbours;
        void Visit(int x,int y)
        {
            if (!grid.Contains(x,y)) return;
            var slot = storage.GetSlot(grid.Index(x,y));
            var other = slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
            if (other != null && !ReferenceEquals(other,item) && !neighbours.Contains(other)) neighbours.Add(other);
        }
    }
}

/// <summary>The selected instance owns the persistent stats and per-affix data.</summary>
public sealed class ModuleAffixState
{
    public ModuleStats Stats { get; set; }
    public long PriceAdjustment { get; set; }
    public int Tier { get; }
    public JObject Data { get; }
    public bool Ruined { get; set; }
    internal ModuleAffixState(int tier,JObject data) { Tier = tier; Data = data; }
}

public sealed class ModuleAffixText : IItemInfoPresentation
{
    public static readonly ModuleAffixText Name = new(), Description = new();
    internal static readonly ModuleAffixText Header = new(), Bonus = new(), Penalty = new(), Stuck = new();
    private ModuleAffixText() { }
}

public enum ModuleAffixTarget { Module, Node, Both }

public sealed class ModuleAffixDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ModuleAffixTarget Target { get; set; }
    public Func<ItemInfo> BuildInfo { get; set; }
    public Action<ModuleAffixState> Initialize { get; set; }
    public Func<ModuleStats,ModuleLayout,ModuleStats> LayoutBonus { get; set; }
    public Action<ModuleAffixState,Random> OnUse { get; set; }
    public IReadOnlyList<ResourceId> Excludes { get; }
    public ModuleAffixDefinition(ResourceId id, params ResourceId[] excludes)
    {
        if (id.Kind != "module_affix") throw new ArgumentException("Expected module_affix.");
        Id = id; Excludes = Array.AsReadOnly((ResourceId[])excludes.Clone());
    }
}

public static class ModuleAffixes
{
    public static readonly ContentFlow<DefinitionWriter<ModuleAffixDefinition>, IReadOnlyDictionary<ResourceId,ModuleAffixDefinition>>
        Definitions = new(new ResourceId("ps","flow","module_affixes"));
    internal static FlowOrdering DefineFlow(RegistrationPlan plan) => plan.DefineDefinitions(Definitions);

    internal static void Register(RegistrationPlan plan, Func<ResourceId,string,string,string,I18n.TextRef> bind) => plan.OnRegister(Definitions,w =>
    {
        ResourceId Id(string id) => new("ps","module_affix",id);
        ModuleAffixDefinition Add(string id,float multiplier,int price,params string[] conflicts)
        {
            var def = new ModuleAffixDefinition(Id(id),Array.ConvertAll(conflicts, Id));
            def.Initialize = m => { m.Stats = m.Stats.Scale(multiplier); m.PriceAdjustment += price*m.Tier; };
            if (bind != null)
            {
                var title = bind(def.Id,"name","mech_module_effect_"+id+"_name",id.Replace('_',' '));
                var body = bind(def.Id,"description","mech_module_effect_"+id+"_desc","");
                object[] args = id switch
                {
                    "premium" or "top_mount" or "side_mount" or "support_node" => new object[] { 20 },
                    "inferior" => new object[] { 19 },
                    "receiver" => new object[] { 10 },
                    "overvolted" => new object[] { 200,10 },
                    "negative_feedback" => new object[] { 25,25 },
                    _ => new object[] { 1 }
                };
                string lastTitle = null, lastBody = null;
                ItemInfo rows = default;
                def.BuildInfo = () =>
                {
                    string name = title.Value, description = body.Value;
                    if (!ReferenceEquals(lastTitle,name) || !ReferenceEquals(lastBody,description))
                    {
                        rows = new ItemInfo(new ItemInfoEntry(name, null, ModuleAffixText.Name),
                            new ItemInfoEntry(body.Format(args), null, ModuleAffixText.Description));
                        lastTitle = name; lastBody = description;
                    }
                    return rows;
                };
            }
            w.Register(def); return def;
        }
        Add("premium",1.2f,40,"inferior","learning_algorithm");
        Add("inferior",.8f,-40,"premium","learning_algorithm");
        Add("receiver",1,15).LayoutBonus = (stats,layout) =>
        {
            int nodes = 0;
            for (int i = 0; i < layout.Neighbours.Count; i++)
                if (layout.Neighbours[i].TryGet<IModuleNode>(out _)) nodes++;
            return stats.Scale(nodes / 10f);
        };
        Add("top_mount",1,15).LayoutBonus = (stats,layout) => layout.Top ? stats.Scale(.2f) : default;
        Add("side_mount",1,15).LayoutBonus = (stats,layout) => layout.Left ? stats.Scale(.2f) : default;
        Add("overvolted",2,0,"learning_algorithm").OnUse = (state,random) => state.Ruined = random.Next(100) < 10;
        Add("degrading",2,0,"learning_algorithm").OnUse = (state,_) =>
        {
            var s = state.Stats;
            static int Degrade(int value) => value > 0 ? value-1 : value;
            state.Stats = new(Degrade(s.Performance),Degrade(s.Efficiency),Degrade(s.Quality));
        };
        var learning = Add("learning_algorithm",1,0,"premium","inferior","negative_feedback","overvolted","degrading");
        learning.Initialize = state =>
        {
            var s = state.Stats;
            state.Data["limits"] = new ModuleStats(Math.Max(0,s.Performance),Math.Max(0,s.Efficiency),Math.Max(0,s.Quality)).Scale(2).Save();
            state.Stats = new(Math.Min(s.Performance,0),Math.Min(s.Efficiency,0),Math.Min(s.Quality,0));
        };
        learning.OnUse = (state,_) =>
        {
            var s = state.Stats; var max = ModuleStats.Read(state.Data["limits"]);
            static int Grow(int n,int limit) => n < limit ? n+1 : n;
            state.Stats = new(Grow(s.Performance,max.Performance),Grow(s.Efficiency,max.Efficiency),Grow(s.Quality,max.Quality));
        };
        Add("negative_feedback",1.25f,0,"learning_algorithm").LayoutBonus = (stats,layout) =>
        {
            ModuleStats sum = default;
            for (int i = 0; i < layout.Neighbours.Count; i++)
            {
                var s = ModuleStats.Permanent(layout.Neighbours[i]);
                sum += new ModuleStats(Math.Min(s.Performance,0),Math.Min(s.Efficiency,0),Math.Min(s.Quality,0));
            }
            return new ModuleStats(sum.Performance / 4, sum.Efficiency / 4, sum.Quality / 4);
        };
        var support = Add("support_node", 1, 0);
        support.Target = ModuleAffixTarget.Node;
        support.LayoutBonus = (basis, layout) =>
        {
            ModuleStats sum = default;
            for (int i = 0; i < layout.Neighbours.Count; i++)
            {
                var neighbour = layout.Neighbours[i];
                if (!neighbour.TryGet<IModuleNode>(out _)) sum += ModuleStats.Permanent(neighbour);
            }
            return new ModuleStats(sum.Performance / 5, sum.Efficiency / 5, sum.Quality / 5);
        };
    });

    public static void AfterRun(SlotStorage storage, SlotGrid grid)
    {
        List<(IGameItem Item, IModuleOnUse Effect)> subscribers = null;
        for (int i = 0; i < grid.Width*grid.Height; i++)
            if (storage.GetSlot(grid.Start+i)?.Item is { } item && item.TryGet<IModuleOnUse>(out var effect))
                (subscribers ??= new()).Add((item,effect));
        if (subscribers == null) return;
        foreach (var (item,effect) in subscribers)
            if (storage.ContainsItem(item)) effect.AfterMachineRun(new ModuleRunContext(storage,item));
    }
}
