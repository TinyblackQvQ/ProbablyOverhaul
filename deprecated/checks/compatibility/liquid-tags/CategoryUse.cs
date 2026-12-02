using System;
using System.Runtime.Serialization;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using NativeItem = global::GameItem;

internal static class CategoryUse
{
    internal const string ToolId = "pack_marker";
    private const string Backpack = "BACKPACK_TAG", Pin = "PINNED_TAG";
    private static (bool Material, bool Food, bool Waste) nativeMembership;
    private sealed class Plain : NativeItem
    {
        internal Plain(string id) : base(id)
        {
            shape = new GridShapeBuilder(1, 1).SetDataFill(1);
            modifiedShape = shape.Clone();
            state.EnableTag("IS_OWNED_TAG");
            modifiedState = state.Clone();
        }
        public override void Validate() { }
        public override void Destroy() { }
    }

    private static NativeItem CreateMarker()
    {
        var tool = new Plain(ToolId);
        tool.SetGameItemType("MATERIAL");
        tool.EnableTag("FOOD");
        tool.EnableTag("HAZARDOUS_WASTE_TAG");
        var inventory = (GameSlotInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory));
        ContainerHelper.AllowOnlyTaggedItem(inventory, Backpack, ownedOnly:true);
        tool.mayThisTargetItemFunc = tool.canThisTargetItemFunc = (_, item) => inventory.mayInventoryAddItemFunc(item, inventory);
        tool.onThisTargetItemFunc = (_, item) => ItemPinHelper.TogglePinned(item);
        return tool;
    }

    internal static (bool, bool, bool) Baseline(ModItemDirectory directory)
    {
        if (!directory.Add(ToolId, CreateMarker)) throw new Exception("register category tool");
        var tool = directory.Create(ToolId);
        nativeMembership = (tool.IsGameItemType("MATERIAL"), tool.IsGameItemType("FOOD"), GeneralHelper.IsHazardousWaste(tool));
        var bag = new Plain("backpack_small");
        bag.EnableTag(Backpack);
        bool allowed = tool.MayTarget(bag) && tool.CanTarget(bag);
        tool.onThisTargetItemFunc(tool, bag);
        bool pinned = ItemPinHelper.IsPinned(bag);
        bag.DisableTag(Backpack);
        return (allowed, pinned, tool.CanTarget(bag));
    }

    internal static void Check(ContentRegistration content, VanillaItemTargets targets, ShopSession shop, (bool, bool, bool) expected)
    {
        using var marker = content.ItemFactory.Create(new ResourceId(ToolUse.Id.Source,"item",ToolId));
        bool Has(string id) => marker.Categories.Contains(new ResourceId("ps", "category", id));
        if ((Has("material"), Has("food"), Has("hazardous_waste")) != nativeMembership ||
            nativeMembership != (true, false, true))
            throw new Exception("Native item types and explicitly mapped policy fields differ after import");
        using var bag = content.ItemFactory.Create(ResourceId.Parse("ps::item/backpack_small"));
        if (!shop.Storage.Place(marker,0,0) || !shop.Storage.Place(bag,2,0)) throw new Exception("place marker and backpack");
        var tool = marker.Get<IItemTargetTool>();
        bool allowed = tool.CanUseOn(bag);
        if (InventoryOrganization.IsPinned(bag) || !targets.TryGet(bag,out var native) ||
            native.state.dict.ContainsKey(Pin) || !shop.TryDropOn(ShopArea.Storage,0,0,ShopArea.Storage,2,0))
            throw new Exception("preview or perform native category tool");
        bool pinned = InventoryOrganization.IsPinned(bag);
        var retained = native.state.GetTag(Pin);
        var snapshot = native.GetTagReadonly(Pin);
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(bag));
        if (!targets.TryGet(restored,out var readback) || !ItemPinHelper.IsPinned(readback) ||
            !InventoryOrganization.SetPinned(shop,bag,false) || retained.IsEnabled() || !snapshot.IsEnabled())
            throw new Exception("persist membership and update a retained native tag on PO action");
        if (!targets.TryGet(marker,out var markerView) || markerView.state.dict.ContainsKey(Pin) ||
            targets.TryEdit(marker,bag,(m,b) => { m.EnableTag(Pin); b.state.DisableTag("IS_OWNED_TAG"); }) ||
            markerView.state.dict.ContainsKey(Pin) || markerView.modifiedState.dict.ContainsKey(Pin))
            throw new Exception("failed edit must restore an originally absent category slot");
        if (targets.TryEdit(marker,bag,(_,b) => { ItemPinHelper.SetPinned(b,true); b.state.DisableTag("IS_OWNED_TAG"); }) ||
            retained.IsEnabled() || InventoryOrganization.IsPinned(bag)) throw new Exception("reject invalid combined edit");
        try
        {
            targets.TryEdit(marker,bag,(_,b) => { ItemPinHelper.SetPinned(b,true); throw new FormatException(); });
            throw new Exception("category exception lost");
        }
        catch (FormatException) { }
        if (ItemPinHelper.IsPinned(native) || InventoryOrganization.IsPinned(bag)) throw new Exception("aborted pin leaked");
        var category = content.Categories.Get(ResourceId.Parse("ps::category/backpack"));
        bag.Categories.Set(category,false);
        if ((allowed,pinned,tool.CanUseOn(bag)) != expected || expected != (true,true,false))
            throw new Exception("native and projected backpack acceptance or pin state differed");
        bag.Destroy();
        if (native.IsTag(Backpack) || retained.IsEnabled()) throw new Exception("destroyed category view still active");
    }
}
