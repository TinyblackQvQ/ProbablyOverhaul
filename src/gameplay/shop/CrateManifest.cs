using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public interface ICrateManifest : IItemComponent
{
    void Stamp(ResourceId table, int luck);
    /// <summary>Populate the crate and record newly added loot, including nested items, for delivery on opening.</summary>
    void GenerateLoot(Action populate);
    /// <summary>Freeze the sealed contents and report their types in inventory order, without granting access to the instances.</summary>
    IReadOnlyList<ItemDefinition> Scan();
    void MarkScanned();
}

internal sealed class CrateManifest : ItemComponent, ICrateManifest, IItemDocumentStateComponent
{
    private ResourceId? table;
    private int luck;
    private bool scanned;
    private List<ItemReference> prizes;
    public void Stamp(ResourceId source, int spawnLuck)
    {
        if (Owner.Lifecycle != ItemLifecycle.Constructing) throw new InvalidOperationException("Stamp during crate generation.");
        table = source;
        luck = spawnLuck;
    }
    public void GenerateLoot(Action populate)
    {
        if (populate == null) throw new ArgumentNullException(nameof(populate));
        var before = Contents();
        populate();
        var after = Contents();
        prizes ??= new();
        prizes.RemoveAll(link => link.Target == null || !after.Contains(link.Target));
        foreach (var item in after)
            if (!before.Contains(item) && item.OwnerId == null) prizes.Add(ItemReference.To(item));
        MarkDataChanged();
    }
    private HashSet<IGameItem> Contents()
    {
        var found = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        foreach (var child in Owner.Components.Contents.PhysicalChildren) ItemContents.CollectTree(child, found);
        return found;
    }
    public IReadOnlyList<ItemDefinition> Scan()
    {
        if (Owner?.Storage is not ILockableStorage { IsLocked: true }) return Array.Empty<ItemDefinition>();
        var contents = new List<ItemDefinition>();
        foreach (var item in Owner.Components.Contents.PhysicalChildren) contents.Add(item.Definition);
        MarkScanned();
        return contents.AsReadOnly();
    }
    public void MarkScanned()
    {
        if (scanned) return;
        scanned = true;
        MarkDataChanged();
    }
    internal void OnOpened(IGameItem box)
    {
        if (table == null) return;
        using var transfer = ItemPossession.BeginTransfer();
        if (!scanned) RerollIfLuckImproved(box);
        if (prizes != null)
        {
            var present = Contents();
            foreach (var link in prizes)
                if (link.Target is { OwnerId: null } prize && present.Contains(prize)) prize.TransferOwnership(box.OwnerId);
            prizes = null;
            MarkDataChanged();
        }
        MarkScanned();
    }
    private void RerollIfLuckImproved(IGameItem box)
    {
        var shop = (box.Components.Possession?.Owner as Player)?.Inventory?.Session;
        if (shop != null && shop.Catalog.Results.Get(ShopLoot.Tables).TryGetValue(table.Value, out var entry) && entry is ICrateLootTable loot)
        {
            var ctx = CrateLoot.Context(shop);
            if (ctx.Luck > luck)
            {
                RerollPrizes(box, loot, ctx);
                luck = ctx.Luck;
            }
        }
    }
    private void RerollPrizes(IGameItem box, ICrateLootTable loot, ItemLootContext context)
    {
        var storage = box.Get<IItemGridStorage>();
        var generated = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        if (prizes != null)
            foreach (var link in prizes)
                if (link.Target is { } item && (item.OwnerId == null || Nullable.Equals(item.OwnerId, box.OwnerId)))
                    generated.Add(item);
        var previous = new List<SlotPlacement>();
        var contents = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        foreach (var root in box.Components.Contents.PhysicalChildren)
        {
            contents.Clear();
            ItemContents.CollectTree(root, contents);
            // A prize container holding someone else's property must survive the reroll intact.
            if (contents.IsSubsetOf(generated) && storage.TryGetPlacement(root, out var place)) previous.Add(place);
        }
        try
        {
            foreach (var place in previous)
                if (!storage.TryExportItem(place.MainIndex, out _)) throw new InvalidOperationException("Cannot remove crate prize.");
            GenerateLoot(() => loot.Fill(storage, context, replace: false));
        }
        catch
        {
            foreach (var place in previous)
                if (!place.Item.IsHeld() && !storage.TryPutItem(place.Item, place.OriginIndex, place.Item.Shape.Rotation))
                    throw new InvalidOperationException("Could not restore crate prize.");
            throw;
        }
        foreach (var place in previous) place.Item.Destroy();
    }
    public string StateKey => "ps::component/crate_manifest";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["table"] = table?.FullId, ["luck"] = luck, ["scanned"] = scanned };
    public JObject SaveData(IItemFactory factory)
    {
        var data = SaveData();
        if (prizes is { Count: > 0 })
        {
            var links = new JArray();
            foreach (var link in prizes)
                if (link.Target is { } item) links.Add(factory.WriteReference(item));
            data["prizes"] = links;
        }
        return data;
    }
    public void ReadData(JObject data, int version, IItemFactory factory)
    {
        ReadData(data, version);
        if (data["prizes"] is not { } token) return;
        if (token is not JArray links) throw new ArgumentException("Invalid crate prize references.");
        prizes = new List<ItemReference>(links.Count);
        foreach (var link in links)
            if (link.Type != JTokenType.Null) prizes.Add(factory.ReadReference(link));
    }
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid crate manifest.");
        table = (string)data["table"] is string id ? ResourceId.Parse(id) : null;
        luck = data.Value<int>("luck");
        scanned = data.Value<bool>("scanned");
        prizes = null;
    }
}
