using System;
using System.Runtime.Serialization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

internal static class Program
{
    const string Key = "BACKPACK_TAG";

    static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    // Only methods operating on the two tag stores are exercised in this headless sample.
    static GameItemElement Native()
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.state = new TagSystem();
        item.state.EnableTag(Key);
        item.modifiedState = item.state.Clone();
        return item;
    }

    static TagState retained;
    static bool Callback(global::GameItem item)
    {
        bool initial = item.IsTag(Key);
        item.ModifyTag(Key, tag => { retained = tag; tag.ToggleEnabled(); }, true);
        return initial;
    }

    static bool AtBoundary(IGameItem po, ItemCategoryDefinition category, global::GameItem native)
    {
        native.state.GetTag(Key).SetEnabled(po.Categories.Contains(category));
        bool initial = Callback(native);
        po.Categories.Set(category, native.state.IsTag(Key));
        return initial;
    }

    static void Main()
    {
        var item = Native();
        var live = item.state.GetTag(Key);
        live.valueInt = 17;
        Check(item.modifiedState.GetTag(Key).valueInt == 17, "shallow clone shares TagState");
        var detached = item.GetTagReadonly(Key);
        detached.valueInt = 90;
        Check(live.valueInt == 17, "readonly result is detached");
        item.GetTagReadonly("absent");
        Check(item.modifiedState.dict.ContainsKey("absent") && !item.state.dict.ContainsKey("absent"), "readonly lookup inserts into effective dictionary only");
        item.state.dict[Key] = new TagState(Key);
        live.valueInt = 24;
        Check(item.GetTagReadonly(Key).valueInt == 24 && item.state.GetTag(Key).valueInt == 0, "dictionary replacement leaves retained and effective references alive");
        item.state.GetTag("disabled-data").valueInt = 12;
        item.state.GetTag("empty");
        var node = new SaveItemNode { itemState = item.state };
        node.OnBeforeSerialize();
        node.OnAfterDeserialize();
        Check(!node.itemState.dict.ContainsKey("empty") && node.itemState.GetTag("disabled-data").valueInt == 12 && !node.itemState.IsTag("disabled-data"), "native save-node callbacks retain disabled nonzero payload and omit empty key");

        using var events = new EventBus(err => throw err);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[]{ new BaseGameContent(liquidSprites: content.Assets) });
        var category = content.Categories.Get(ResourceId.Parse("ps::category/backpack"));
        using var po = content.ItemFactory.Create(ResourceId.Parse("ps::item/backpack_small"));
        var baseline = Native();
        var linked = Native();
        var inventory = (GameSlotInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory));
        ContainerHelper.AllowOnlyTaggedItem(inventory, Key);
        var accepts = inventory.mayInventoryAddItemFunc;
        Check(po.Categories.Contains(category), "backpack starts with category from definition");
        Check(accepts(baseline, inventory) && accepts(linked, inventory), "native tagged inventory callback admits both before change");
        bool before = Callback(baseline);
        Check(AtBoundary(po, category, linked) == before && !po.Categories.Contains(category) && baseline.IsTag(Key) == linked.IsTag(Key), "same callback removes category on native and bound PO item");
        Check(!accepts(baseline, inventory) && !accepts(linked, inventory), "native tagged inventory callback rejects both after change");
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(po));
        Check(!restored.Categories.Contains(category), "PO item snapshot restores category override");
        restored.Categories.Set(category, true);
        Check(AtBoundary(restored, category, linked), "original callback observes PO-side change on next entry");
        retained.valueEnabled = true;
        Check(linked.IsTag(Key) && !restored.Categories.Contains(category), "write after callback is visible natively and missed by boundary");
    }
}
