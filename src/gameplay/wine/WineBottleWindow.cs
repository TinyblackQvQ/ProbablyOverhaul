using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

public sealed partial class WineBottle : IItemGridStorage, IItemSlotAdmission, IItemInventoryPanel, IItemPanelCommands, IShopItemCommands
{
    public SlotGrid Grid => IngredientGrid;
    public int Revision => storage.Version;
    public int SectionCount => 1;
    public SlotGrid Region(int section) => IngredientGrid;
    public int VisibleWidth(int section) => IngredientGrid.Width;
    public string SectionTitleKey(int section) => "mech_wine_label_ingredient";
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage.TryGetPlacement(item, out placement);
    public ISlotBase GetSlot(int index) => storage.GetSlot(index);
    public int FindInput(IGameItem item)
    {
        for (int i = 0; i < storage.Count; i++) if (CanPutItem(item, i)) return i;
        return -1;
    }
    public int NextExport()
    {
        if (Stage == WineStage.Preparing)
            foreach (var slot in storage.Contents) return slot.MainIndex;
        return -1;
    }
    public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        Stage == WineStage.Preparing && !starting && IngredientGrid.ContainsIndex(index) && item?.Lifecycle == ItemLifecycle.Alive &&
        !ReferenceEquals(item, Owner) && definition.IngredientInputHandler.Value(item) &&
        storage.CanPutGrid(item, IngredientGrid, index % IngredientGrid.Width, index / IngredientGrid.Width, rotation ?? item.Shape.Rotation);
    public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        CanPutItem(item, index, rotation, side) && TryPutIngredient(item, index % IngredientGrid.Width, index / IngredientGrid.Width, rotation ?? item.Shape.Rotation);
    public bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        item = null;
        return Stage == WineStage.Preparing && IngredientGrid.ContainsIndex(index) && TryTakeIngredient(index % IngredientGrid.Width, index / IngredientGrid.Width, out item);
    }

    public int Count => 1;
    public string TitleKey => "mech_blender_label_control";
    public string LabelKey(int index) => "mech_wine_start_fermenting";
    public string Label(int index) => definition.StartText?.Value ?? LabelKey(index);
    public bool CanExecute(int index) => index == 0 && !starting && Stage == WineStage.Preparing && UnplacedCount == 0;
    public bool Execute(int index, ShopItemCommandContext context)
    {
        void ToBackCounter(IGameItem item) => context.Shop.RestoreItem(item);
        return StartFromWindow(index, item => context.TryPutInHolder(item, ToBackCounter), context.Shop);
    }

    public bool Execute(int index) => StartFromWindow(index, item =>
    {
        // An inventory-less caller can collect the original instance through TryTakeUnplacedIngredient.
        unplaced.Add((-1, -1), item);
        MarkDataChanged();
    }, null);

    private bool StartFromWindow(int index, Action<IGameItem> returnIngredient, ShopSession shop)
    {
        if (!CanExecute(index)) return false;
        var returned = new List<IGameItem>();
        var result = WineStartResult.AlreadyStarted;
        List<Exception> failures = null;
        try { result = TryStartFermentation(returned); }
        catch (Exception error) { failures = new() { error }; }
        foreach (var item in returned)
        {
            try { returnIngredient(item); }
            catch (Exception error) { (failures ??= new()).Add(error); }
        }
        if (failures != null) throw new AggregateException("Fermentation or ingredient return failed.", failures);
        if (shop != null && result is WineStartResult.MissingIngredients or WineStartResult.InsufficientLiquid)
        {
            var msg = result == WineStartResult.MissingIngredients ? definition.NoIngredientsText : definition.NoWaterText;
            if (msg != null) shop.Announce(new Dialogue.DialogueText(msg, null), warning: true);
        }
        return result == WineStartResult.Started;
    }
}
