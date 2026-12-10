using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>Randomize the shape and optional affixes of a freshly generated module.</summary>
public interface IModuleLootRoll : IItemComponent { void Roll(Random random, bool withAffixes); }

/// <summary>Optional capability for setting a generated module's base stats.</summary>
public interface IConfigurableModuleStats : IItemComponent
{
    IModifiableProperty<ModuleStats, ModuleStatModifier> Bonuses { get; }
    event Action BaseStatsChanged;
    void SetBaseStats(ModuleStats stats);
}

/// <summary>Optional affix slots on a module instance. Use the registered ID in a drop initializer.</summary>
public interface IModuleAffixes : IItemComponent
{
    int Count { get; }
    ModuleAffixDefinition GetAffix(int index);
    bool TryAddAffix(ResourceId id);
    bool CanRemoveAffix(ResourceId id);
    bool TryRemoveAffix(ResourceId id);
    bool TryReplaceAffix(ResourceId currentId, ResourceId replacementId);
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
    public bool Installed { get; }
    private readonly List<IGameItem> neighbours;
    public IReadOnlyList<IGameItem> Neighbours => (IReadOnlyList<IGameItem>)neighbours ?? Array.Empty<IGameItem>();
    internal ModuleLayout(IGameItem item, bool includeNeighbours)
    {
        Top = Left = Installed = false;
        neighbours = null;
        var storage = item.Slots();
        if (storage?.GridOf(item) is not SlotGrid grid || !storage.TryGetPlacement(item, out var position)) return;
        Installed = true;
        var shape = item.Shape;
        int origin = position.OriginIndex - grid.Start;
        var adjacent = includeNeighbours ? new List<IGameItem>() : null;
        for (int y = 0; y < shape.Grid.GetHeight(shape.Rotation); y++)
            for (int x = 0; x < shape.Grid.GetWidth(shape.Rotation); x++)
            {
                if (!shape.Grid.Contains(x,y,shape.Rotation)) continue;
                int cx = origin % grid.Width + x, cy = origin / grid.Width + y;
                if (cx == 0) Left = true;
                if (cy == 0) Top = true;
                if (includeNeighbours) { Visit(cx-1,cy); Visit(cx+1,cy); Visit(cx,cy-1); Visit(cx,cy+1); }
            }
        neighbours = adjacent;
        void Visit(int x,int y)
        {
            if (!grid.Contains(x,y)) return;
            var slot = storage.GetSlot(grid.Index(x,y));
            var other = slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
            if (other != null && !ReferenceEquals(other,item) && !adjacent.Contains(other)) adjacent.Add(other);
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
    public static readonly ModuleAffixText Header = new(), Bonus = new(), Penalty = new(), Stuck = new();
    private ModuleAffixText() { }
}

public enum ModuleAffixTarget { Module, Node, Both }

public sealed class ModuleAffixDefinition : FunctionDefinition
{
    internal static readonly Action<ModuleAffixState> NoStateAction = static _ => { };
    internal static readonly Action<ModuleAffixBinding> NoBinding = static _ => { };
    internal static readonly Action<ModuleAffixState, Random> NoUse = static (_, _) => { };
    public ModuleAffixTarget Target { get; }
    public bool Reversible { get; set; }
    public bool IsReversible => Reversible || Remove.Value != NoStateAction;
    public HandlerSlot<Func<ItemInfo>> BuildInfo { get; }
    public HandlerSlot<Action<ModuleAffixState>> Initialize { get; }
    public HandlerSlot<Action<ModuleAffixState>> Remove { get; }
    public HandlerSlot<Action<ModuleAffixBinding>> OnMount { get; }
    public HandlerSlot<Action<ModuleAffixBinding>> OnUnmount { get; }
    public HandlerSlot<Action<ModuleAffixState, Random>> OnUse { get; }
    public IReadOnlyList<ResourceId> Excludes { get; }

    public ModuleAffixDefinition(ResourceId id, params ResourceId[] excludes) : this(id, ModuleAffixTarget.Module, excludes) { }
    public ModuleAffixDefinition(ResourceId id, ModuleAffixTarget target, params ResourceId[] excludes) : base(id)
    {
        if (id.Kind != "module_affix") throw new ArgumentException("Expected module_affix.");
        Target = target;
        Excludes = Array.AsReadOnly((ResourceId[])excludes.Clone());
        BuildInfo = DefineFunction<Func<ItemInfo>>(static () => default, nameof(BuildInfo));
        Initialize = DefineFunction(NoStateAction, nameof(Initialize));
        Remove = DefineFunction(NoStateAction, nameof(Remove));
        OnMount = DefineFunction(NoBinding, nameof(OnMount));
        OnUnmount = DefineFunction(NoBinding, nameof(OnUnmount));
        OnUse = DefineFunction(NoUse, nameof(OnUse));
    }
}

public static class ModuleAffixes
{
    public static readonly ContentFlow<DefinitionWriter<ModuleAffixDefinition>, IReadOnlyDictionary<ResourceId,ModuleAffixDefinition>>
        Definitions = new(new ResourceId("ps","flow","module_affixes"));
    internal static FlowOrdering DefineFlow(RegistrationPlan plan) => plan.DefineDefinitions(Definitions);

    /// <summary>Inverts a truncated float multiplier on a module stat matching upstream ModuleEffectHelper.UndoStatMult.</summary>
    public static int UndoScaledStat(int stat, float multiplier)
    {
        if (stat == 0 || multiplier <= 0f) return stat;
        int approx = (int)Math.Round(stat / multiplier, MidpointRounding.ToEven);
        int best = 0;
        bool found = false;
        for (int candidate = approx - 2; candidate <= approx + 2; candidate++)
        {
            if ((int)(candidate * multiplier) == stat && (!found || Math.Abs(candidate) > Math.Abs(best)))
            {
                best = candidate;
                found = true;
            }
        }
        return found ? best : (int)(stat / multiplier);
    }

    public static ModuleStats UndoScale(ModuleStats stats, float multiplier) =>
        new(UndoScaledStat(stats.Performance, multiplier), UndoScaledStat(stats.Efficiency, multiplier), UndoScaledStat(stats.Quality, multiplier));

    internal static void Register(RegistrationPlan plan, Func<ResourceId,string,string,string,I18n.TextRef> bind) => plan.OnRegister(Definitions,w =>
    {
        var readers = w.Results.Get(ModuleStatReader.Definitions);
        ResourceId Id(string id) => new("ps","module_affix",id);
        ModuleAffixDefinition Add(string id,float multiplier,int price,params string[] conflicts)
            => AddFor(ModuleAffixTarget.Module, id, multiplier, price, conflicts);
        ModuleAffixDefinition AddFor(ModuleAffixTarget target, string id, float multiplier, int price, params string[] conflicts)
        {
            var def = new ModuleAffixDefinition(Id(id),target,Array.ConvertAll(conflicts, Id)) { Reversible = true };
            w.Register(def);
            w.ReplaceMain(def.Initialize, m => { m.Stats = m.Stats.Scale(multiplier); m.PriceAdjustment += price*m.Tier; });
            w.ReplaceMain(def.Remove, m =>
            {
                if (multiplier != 1f) m.Stats = UndoScale(m.Stats, multiplier);
                m.PriceAdjustment -= price * m.Tier;
            });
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
                w.ReplaceMain(def.BuildInfo, () =>
                {
                    string name = title.Value, description = body.Value;
                    if (!ReferenceEquals(lastTitle,name) || !ReferenceEquals(lastBody,description))
                    {
                        rows = new ItemInfo(new ItemInfoEntry(name, null, ModuleAffixText.Name),
                            new ItemInfoEntry(body.Format(args), null, ModuleAffixText.Description));
                        lastTitle = name; lastBody = description;
                    }
                    return rows;
                });
            }
            return def;
        }
        Add("premium",1.2f,40,"inferior","learning_algorithm");
        Add("inferior",.8f,-40,"premium","learning_algorithm");
        w.ReplaceMain(Add("receiver",1,15).OnMount, effect =>
            effect.WatchLayout(ModuleLayoutInput.Neighbours, layout =>
            {
                int nodes = 0;
                foreach (var neighbour in layout.Neighbours) if (neighbour.TryGet<IModuleNode>(out _)) nodes++;
                if (nodes == 0) effect.ClearModifier();
                else effect.SetModifier(new ModuleStatModifier(fraction: nodes / 10f));
            }));
        void Edge(string id, Func<ModuleLayout, bool> touches) =>
            w.ReplaceMain(Add(id,1,15).OnMount, effect =>
                effect.WatchLayout(ModuleLayoutInput.Edges, layout =>
                {
                    if (touches(layout)) effect.SetModifier(new ModuleStatModifier(fraction: .2f));
                    else effect.ClearModifier();
                }));
        Edge("top_mount", static layout => layout.Top);
        Edge("side_mount", static layout => layout.Left);
        w.ReplaceMain(Add("overvolted",2,0,"learning_algorithm").OnUse, (state,random) => state.Ruined = random.Next(100) < 10);
        w.ReplaceMain(Add("degrading",2,0,"learning_algorithm").OnUse, (state,_) =>
        {
            var s = state.Stats;
            static int Degrade(int value) => value > 0 ? value-1 : value;
            state.Stats = new(Degrade(s.Performance),Degrade(s.Efficiency),Degrade(s.Quality));
        });
        var learning = Add("learning_algorithm",1,0,"premium","inferior","negative_feedback","overvolted","degrading");
        w.ReplaceMain(learning.Initialize, state =>
        {
            var s = state.Stats;
            state.Data["limits"] = new ModuleStats(Math.Max(0,s.Performance),Math.Max(0,s.Efficiency),Math.Max(0,s.Quality)).Scale(2).Save();
            state.Stats = new(Math.Min(s.Performance,0),Math.Min(s.Efficiency,0),Math.Min(s.Quality,0));
        });
        w.ReplaceMain(learning.Remove, state =>
        {
            if (state.Data["limits"] is JArray limits)
            {
                var max = ModuleStats.Read(limits);
                static int Restore(int current, int limit) => limit > 0 ? limit / 2 : current;
                var current = state.Stats;
                state.Stats = new(Restore(current.Performance, max.Performance), Restore(current.Efficiency, max.Efficiency), Restore(current.Quality, max.Quality));
                state.Data.Remove("limits");
            }
        });
        w.ReplaceMain(learning.OnUse, (state,_) =>
        {
            var s = state.Stats; var max = ModuleStats.Read(state.Data["limits"]);
            static int Grow(int n,int limit) => n < limit ? n+1 : n;
            state.Stats = new(Grow(s.Performance,max.Performance),Grow(s.Efficiency,max.Efficiency),Grow(s.Quality,max.Quality));
        });
        w.ReplaceMain(Add("negative_feedback",1.25f,0,"learning_algorithm").OnMount, effect =>
            effect.WatchLayout(ModuleLayoutInput.NeighbourStats, layout =>
            {
                ModuleStats sum = default;
                foreach (var neighbour in layout.Neighbours)
                {
                    var s = ModuleStatReader.Permanent(readers, neighbour);
                    sum += new ModuleStats(Math.Min(s.Performance,0),Math.Min(s.Efficiency,0),Math.Min(s.Quality,0));
                }
                if (sum.Equals(default)) effect.ClearModifier();
                else effect.SetModifier(new ModuleStatModifier(new ModuleStats(sum.Performance / 4, sum.Efficiency / 4, sum.Quality / 4)));
            }));
        w.ReplaceMain(AddFor(ModuleAffixTarget.Node,"support_node",1,0).OnMount, effect =>
            effect.WatchLayout(ModuleLayoutInput.NeighbourStats, layout =>
            {
                ModuleStats sum = default;
                foreach (var neighbour in layout.Neighbours)
                    if (!neighbour.TryGet<IModuleNode>(out _)) sum += ModuleStatReader.Permanent(readers, neighbour);
                if (sum.Equals(default)) effect.ClearModifier();
                else effect.SetModifier(new ModuleStatModifier(new ModuleStats(sum.Performance / 5, sum.Efficiency / 5, sum.Quality / 5)));
            }));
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
