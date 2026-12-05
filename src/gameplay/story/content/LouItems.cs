using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class LouItems
{
    internal static readonly ResourceId Transmitter = StockItem.Item("republic_transmitter");
    internal static readonly ResourceId Locker = StockItem.Item("lou_locker");
    internal static readonly ResourceId ToyBox = StockItem.Item("evidence_box");
    internal static readonly ResourceId Prank = StockItem.Item("lou_bomb");
    internal static readonly ResourceId Notice = new("ps", "wanted_notice", "wanted5");

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            StockItem.Define(w, Transmitter.Id, "Republic Transmitter", 0, "Items/items_misc", Transmitter.Id, 1, 1,
                b => b.Add<INotForResale>(NotForResale.Instance), "protected_property");
            StockItem.Define(w, "lou_old_orders", "Old Orders", 0, "Items/items_misc", "aug_id_guide", 2, 2, null, "document");
            var loot = w.Categories.Get(StockItem.Category("container"));
            var pack = w.Categories.Get(StockItem.Category("backpack"));
            var storage = w.Categories.Get(StockItem.Category("storage"));
            var package = w.Categories.Get(StockItem.Category("storable_package"));
            var value = w.Texts.Bind(Locker, "requested_value");
            var nights = w.Texts.Bind(Locker, "nights");
            StockItem.DefineGrid(w, Locker.Id, "Lou's Locker", 15, new ShopSpriteReference("Items/items_container", "evidence_box_u"),
                6, 4, 10, 7, i => !i.Categories.Contains(pack) && !i.Categories.Contains(storage) &&
                    (!i.Categories.Contains(loot) || i.Categories.Contains(package)), (layout, b) =>
                {
                    new ItemGridContainer(b.Factory, layout).BindInventory(b);
                    var info = new LockerInfo(value, nights);
                    b.Add<IItemInfoProvider>(info);
                    b.Add<ISeizureProtectedStorage>(info);
                }, "container", "protected_property");
            w.SetWindowBuilder(Locker, ItemInventoryWindow.FromItem);
            var liveName = w.Texts.Bind(Prank, "name");
            var liveDesc = w.Texts.Bind(Prank, "description");
            var fakeName = w.Texts.Bind(Prank, "disarmed_name");
            var fakeDesc = w.Texts.Bind(Prank, "disarmed_description");
            var prank = StockItem.Define(w, Prank.Id, "Lou's Bomb", 0, "Items/itematlas", "c4", 3, 3,
                b =>
                {
                    var state = new LouPrank();
                    b.Add<IArmedPrank>(state);
                    b.Add<IPlayerItemUse>(state);
                    b.Add<ILateNightProcessor>(state);
                }, "protected_property");
            prank.NameSource = i => (i.Get<IArmedPrank>().Armed ? liveName : fakeName).Value;
            prank.DescriptionSource = i => (i.Get<IArmedPrank>().Armed ? liveDesc : fakeDesc).Value;
        });
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            var box = w.Items.Get(ToyBox);
            var name = w.Texts.Bind(ToyBox, "lou_name");
            var flavor = w.Texts.Bind(ToyBox, "lou_flavor");
            var important = w.Categories.Get(StockItem.Category("protected_property"));
            var previousName = box.NameSource;
            var previousDesc = box.DescriptionSource;
            box.NameSource = i => i.Get<LouToyBox>().IsStoryBox ? name.Value : previousName(i);
            box.DescriptionSource = i => i.Get<LouToyBox>().IsStoryBox ? "" : previousDesc(i);
            box.Extend(b =>
            {
                b.TryGet<IItemFlavorText>(out var ordinary);
                b.Remove<IItemFlavorText>();
                var state = new LouToyBox(ordinary, flavor, important);
                b.Add<LouToyBox>(state);
                b.Add<ISeizureProtectedStorage>(state);
                b.Add<IItemFlavorText>(state);
            });
            w.SetWindowBuilder(ToyBox, item =>
            {
                var window = ItemInventoryWindow.FromItem(item);
                if (window is ItemInventoryWindow inventory && item.Get<LouToyBox>() is { IsStoryBox: true } boxState)
                    inventory.Opened = boxState.Peek;
                return window;
            });
            var round = w.Items.Get(StockItem.Item("lou_etched_round"));
            var roundText = w.Texts.Bind(round.Id, "flavor");
            var keeper = w.Texts.Bind(round.Id, "shopkeeper");
            round.DescriptionSource = _ => "";
            round.Extend(b =>
            {
                b.Remove<IItemFlavorText>();
                b.Add<IItemFlavorText>(new EtchedFlavor(roundText, keeper));
            });
        });
    }

    private sealed class EtchedFlavor : IItemFlavorText, ISharableComponent
    {
        private readonly TextRef flavor, name;
        internal EtchedFlavor(TextRef flavor, TextRef name) { this.flavor = flavor; this.name = name; }
        public string Text => flavor.Format(name.Value);
    }

    private sealed class LockerInfo : IItemInfoProvider, ISharableComponent, ISeizureProtectedStorage
    {
        public bool ProtectsContents => true;
        private readonly TextRef value, nights;
        internal LockerInfo(TextRef value, TextRef nights) { this.value = value; this.nights = nights; }
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
    var item = context.Item;
            if (item.Components.Possession?.Owner is not Player player || player.Inventory?.Session is not ShopSession shop ||
                !LouVisits.LockerOutstanding(shop)) return;
            long credited = ContentValue(item);
            int required = LouVisits.Demand(shop) / 2;
            output.Add(new ItemInfoEntry(value.Format(credited, required), null, credited >= required ? ItemHintStyle.Complete : ItemHintStyle.Warning));
            output.Add(new ItemInfoEntry(nights.Format(Math.Max(0, LouVisits.Day(shop, "locker") + 3 - shop.Day)), null, ItemHintStyle.Progress));
        }
    }

    internal static IEnumerable<IGameItem> Children(IGameItem parent)
    {
        if (parent.Components.Contents is not { } contents) yield break;
        foreach (var child in contents.PhysicalChildren)
        {
            yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }

    internal static long ContentValue(IGameItem box)
    {
        decimal value = 0;
        foreach (var child in Children(box))
            if (!child.Definition.Id.Equals(Transmitter)) value += Math.Max(0, child.UnitValue);
        return (long)Math.Min(int.MaxValue, value);
    }

    internal sealed class LouPrank : ItemComponent, IArmedPrank, IPlayerItemUse, ILateNightProcessor, IItemStateComponent
    {
        public bool Armed { get; private set; } = true;
        public DialogueText ActionName => ItemActionText.Use;
        public bool CanUse(Player player) => Armed && player.HeldItems.Contains(Owner);
        public bool TryUse(Player player)
        {
            if (!CanUse(player)) return false;
            Disarm();
            return true;
        }
        public void ProcessLateNight() => Disarm();
        private void Disarm() { if (Armed) { Armed = false; MarkDataChanged(); } }
        public string StateKey => "probablystolen::component/lou_prank";
        public int SchemaVersion => 1;
        public JObject SaveData() => new() { ["armed"] = Armed };
        public void ReadData(JObject data, int version)
        {
            if (version != 1 || data["armed"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid Lou prank.");
            Armed = (bool)data["armed"];
        }
    }
}

public interface IArmedPrank : IItemComponent { bool Armed { get; } }

internal sealed class LouToyBox : ItemComponent, IItemFlavorText, ISeizureProtectedStorage, IItemDocumentStateComponent, IOptionalItemStateComponent
{
    private readonly IItemFlavorText ordinary;
    private readonly TextRef story;
    private List<ItemReference> toys;
    private readonly ItemCategoryDefinition important;
    internal LouToyBox(IItemFlavorText ordinary, TextRef story, ItemCategoryDefinition important)
    { this.ordinary = ordinary; this.story = story; this.important = important; }
    internal bool IsStoryBox => toys != null;
    public bool ProtectsContents => IsStoryBox;
    public bool HasStoredState => IsStoryBox;
    public string Text => IsStoryBox ? story.Value : ordinary?.Text;
    internal bool Opened { get; private set; }
    internal void Peek() { if (IsStoryBox && !Opened) { Opened = true; MarkDataChanged(); } }
    internal void Fill(ShopSession shop, IEnumerable<ResourceId> contents)
    {
        if (Owner.Storage is ILockableStorage storage) storage.Unlock();
        Owner.Categories.Set(important, true);
        toys = new List<ItemReference>();
        foreach (var id in contents)
        {
            var toy = shop.ItemFactory.Create(id);
            var slot = Owner.Storage.FindInput(toy);
            if (slot < 0 || !Owner.Storage.TryPutItem(toy, slot)) { toy.Destroy(); continue; }
            toy.Categories.Set(important, true);
            toys.Add(ItemReference.To(toy));
        }
        MarkDataChanged();
    }
    internal string Collect(ShopSession shop)
    {
        var originals = new HashSet<IGameItem>(toys.Where(r => r?.Target != null).Select(r => r.Target));
        var descendants = LouItems.Children(Owner).ToArray();
        bool taken = descendants.Count(originals.Contains) < toys.Count;
        if (descendants.Any(i => i.Definition.Id.Equals(LouItems.Transmitter))) LouVisits.Capture(shop, Owner);
        // Process children before their parents. Extra items inside the player's own package travel with it.
        for (int i = descendants.Length - 1; i >= 0; --i)
        {
            var item = descendants[i];
            if (item.Lifecycle != ItemLifecycle.Alive || item.ImmediateHolder() is not IItemOwnedComponent parent) continue;
            bool parentStays = parent.Owner != Owner && !originals.Contains(parent.Owner);
            if (originals.Contains(item))
            {
                if (parentStays) item.Destroy();
            }
            else if (!parentStays && item.Slots() is { } slots && slots.TryGetPlacement(item, out var at) &&
                parent is IItemSlotTransfer holder && holder.TryExportItem(at.MainIndex, out var removed))
                shop.RestoreItem(removed, ShopArea.FrontCounter);
        }
        Owner.Destroy();
        return taken ? "taken" : Opened ? "peeked" : "untouched";
    }
    public string StateKey => "probablystolen::component/lou_toys";
    public int SchemaVersion => 1;
    public void ResetState() { toys = null; Opened = false; }
    public JObject SaveData() => new() { ["opened"] = Opened };
    public JObject SaveData(IItemFactory f)
    {
        var data = SaveData();
        data["toys"] = new JArray(toys.Select(r => r?.Target == null ? JValue.CreateNull() : f.Document.WriteReference(r)));
        return data;
    }
    public void ReadData(JObject data, int version) => ReadData(data, version, null);
    public void ReadData(JObject data, int version, IItemFactory f)
    {
        if (version != 1 || data["toys"] is not JArray ids) throw new ArgumentException("Invalid Lou toy box.");
        Opened = data.Value<bool>("opened");
        toys = ids.Select(id => id.Type == JTokenType.Null ? null : f.Document.ReadReference(id)).ToList();
    }
}
