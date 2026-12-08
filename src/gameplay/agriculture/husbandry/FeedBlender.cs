using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Agriculture;

public interface IFeedBlender : IItemComponent
{
    AnimalEnclosure Intake { get; }
    bool AutoBlend { get; }
    void SetAutoBlend(bool enabled);
    bool Blend();
    void EmptyStoredFeed();
}

internal sealed class FeedBlender : ItemComponent, ProbablyOverhaul.Shop.IItemContextActions, IFeedBlender, IAutoFlushStorage, IManualMachineAction, IFixedUpdatable, IItemRuntimeLifecycle, IItemStateComponent
{
    public bool Activate() => Blend();
    private readonly IItemFactory factory;
    private readonly LivestockFeedDispenser dispenser;
    private bool pending, blendedDuringInsertion, blending;
    private IDisposable nextFrame;
    public AnimalEnclosure Intake { get; }
    public bool AutoBlend { get; private set; }

    internal FeedBlender(IItemFactory factory, EquipmentGrid grid, LivestockFeedDispenser dispenser)
    {
        this.factory = factory;
        this.dispenser = dispenser;
        Intake = grid.Area;
        grid.Inserted = OnInserted;
    }
    internal static bool Accepts(IGameItem item) => item.TryGet<IGridAccessory>(out _) ||
        item.TryGet<IHarvestableStock>(out _) ||
        item.TryGet<IItemCalories>(out var edible) && edible.Calories.HasValue;

    public void GetActions(IGameItem item, Players.Player player, System.Collections.Generic.ICollection<Shop.ItemContextAction> actions) =>
        actions.Add(new Shop.ItemContextAction(Dialogue.ItemActionText.Toggle, () => SetAutoBlend(!AutoBlend)));

    public void SetAutoBlend(bool enabled)
    {
        Owner.Runtime?.RequireMainThread();
        if (AutoBlend == enabled) return;
        if (blendedDuringInsertion) ItemSound.Play(Owner, GameAudio.Blender);
        pending = blendedDuringInsertion = false;
        AutoBlend = enabled;
        ItemSound.Play(Owner, GameAudio.MechanicalClick);
        CancelFrame();
        if (enabled) Blend();
        MarkDataChanged();
    }
    private void OnInserted(IGameItem item)
    {
        if (!AutoBlend || blending) return;
        pending = true;
        Schedule(Owner.Runtime);
        blendedDuringInsertion |= BlendExcept(item);
    }
    public void OnMount(ItemRuntimeContext context) => Schedule(context);
    public void OnUnmount() => CancelFrame();
    private void Schedule(ItemRuntimeContext context)
    {
        if (pending && context != null) nextFrame ??= context.NextFrame(FinishPending);
    }
    private void CancelFrame()
    {
        nextFrame?.Dispose();
        nextFrame = null;
    }
    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (Owner.Runtime == null && pending) FinishPending();
    }
    private void FinishPending()
    {
        nextFrame = null;
        if (!pending) return;
        pending = false;
        bool alreadyBlended = blendedDuringInsertion;
        blendedDuringInsertion = false;
        if (BlendExcept(null) || alreadyBlended) ItemSound.Play(Owner, GameAudio.Blender);
    }
    public bool FlushPending()
    {
        if (!pending || !AutoBlend || blending || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        if (!BlendExcept(null)) return false;
        blendedDuringInsertion = true;
        return true;
    }
    public bool Blend()
    {
        if (!BlendExcept(null)) return false;
        ItemSound.Play(Owner, GameAudio.Blender);
        return true;
    }
    private bool BlendExcept(IGameItem except)
    {
        Owner.Runtime?.RequireMainThread();
        if (blending) return false;
        blending = true;
        try
        {
            bool changed = false;
            var holder = StockProcessing.OuterHolder(Owner);
            var overflow = ShopAnimalAreas.For(holder)?.OverflowAreas;
            var residents = Intake.Residents();
            void ProcessStock(StockHabitat habitat)
            {
                foreach (var item in residents)
                    if (item != except && Intake.Contains(item) && item.TryGet<IHarvestableStock>(out var stock) && stock.Habitat == habitat)
                        changed |= StockProcessing.Cut(item, stock, factory, Intake, dispenser, true, overflow, HarvestLedger.For(holder));
            }
            ProcessStock(StockHabitat.Land);
            ProcessStock(StockHabitat.Water);
            foreach (var item in Intake.Residents())
                if (item != except && !item.TryGet<IHarvestableStock>(out _) && !item.TryGet<IGridAccessory>(out _)) changed |= dispenser.TryLoad(item);
            return changed;
        }
        finally { blending = false; }
    }
    public void EmptyStoredFeed() => dispenser.Empty();
    public string StateKey => "probablystolen::component/feed_blender";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["auto"] = AutoBlend };
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unknown blender state.");
        CancelFrame();
        AutoBlend = data.Value<bool>("auto");
        pending = blendedDuringInsertion = false;
    }
}
