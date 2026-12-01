using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal sealed class BlackLamp : ItemComponent, IDisplayVisitor, IPlayerItemUse, IItemInfoProvider, IItemStateComponent
{
    private static readonly ResourceId[] customers = Array.ConvertAll(new[] { "foodThief", "pettyThief", "thief" }, OpeningSchedule.Customer);
    private static readonly ResourceId Click = new("ps","sound","click_vintage");
    private static readonly int[] chances = { 30, 20, 10 };
    private static readonly ShopSpriteReference off = new("Items/items_sign", "black_lamp");
    private static readonly ShopSpriteReference[] lit = Array.ConvertAll(new[] { 2, 3, 1 }, n => new ShopSpriteReference("Items/items_sign", "black_lamp_on_alt_" + n));
    private readonly TextRef signal, hint;
    private readonly TextRef[] names;
    private int target, shownTarget = -1, shownChance;
    private long shownLanguage;
    private string signalLine;
    private BlackLamp(TextRef signal, TextRef hint, TextRef[] names) { this.signal = signal; this.hint = hint; this.names = names; }
    internal static void Attach(ItemWriter writer)
    {
        var texts = writer.Texts.ForSource(writer.Source);
        var names = Array.ConvertAll(customers, id => texts.Bind(id, "name"));
        var lampId = StockItem.Item("black_lamp");
        var signal = texts.Bind(lampId, "signaling");
        var hint = texts.Bind(lampId, "switch_hint");
        writer.Items.Get(StockItem.Item("black_lamp")).Extend(b =>
        {
            var lamp = new BlackLamp(signal, hint, names);
            b.Add<IDisplayVisitor>(lamp); b.Add<IPlayerItemUse>(lamp); b.Add<IItemInfoProvider>(lamp);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => lamp.Display == null ? off : lit[lamp.target]));
        });
    }
    private ShopGrid Display => Owner.ImmediateHolder() is ShopGrid { Area: ShopArea.DisplayCase } grid && grid.Contains(Owner) ? grid : null;
    public ResourceId Customer => customers[target];
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner);
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        Select((target + 1) % customers.Length);
        ItemSound.Play(Owner, Click);
        return true;
    }
    private void Select(int index)
    {
        target = index;
        if (Display?.Session is { } shop) shop.DisplayLampCounts.Invalidate();
        MarkDataChanged();
    }
    public int Chance(ShopSession shop)
    {
        int count = shop.DisplayLampCounts.Count(shop.GetGrid(ShopArea.DisplayCase), target);
        return count == 0 ? 0 : Math.Clamp(count * chances[target] + (int)shop.Player.Reputation.ForFaction(FactionRanks.Market).Amount / 2, 0, 95);
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        int chance = Display?.Session is { } shop ? Chance(shop) : -1;
        if (shownTarget != target || shownChance != chance || shownLanguage != signal.Revision)
        {
            signalLine = signal.Format(names[target].Value);
            if (chance >= 0) signalLine += " (" + chance + "%)";
            shownTarget = target; shownChance = chance; shownLanguage = signal.Revision;
        }
        output.Add(new ItemInfoEntry(signalLine, null, Presentation.ItemHintStyle.Signal));
        output.Add(new ItemInfoEntry(hint.Value, null, Presentation.ItemHintStyle.Instruction));
    }
    public string StateKey => "ps::component/black_lamp";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["signal"] = target };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data["signal"]?.Type != JTokenType.Integer || (uint)(int)data["signal"] >= customers.Length)
            throw new ArgumentException("Invalid black lamp signal.");
        Select((int)data["signal"]);
    }
    internal sealed class DisplayCounts
    {
        private readonly int[] counts = new int[customers.Length];
        private int version;
        private bool dirty = true;
        internal void Invalidate() => dirty = true;
        internal int Count(ShopGrid display, int index)
        {
            if (dirty || version != display.PlacementVersion)
            {
                Array.Clear(counts, 0, counts.Length);
                foreach (var place in display.Placed)
                    if (place.Item.TryGet<IDisplayVisitor>(out var visitor) && visitor is BlackLamp lamp) counts[lamp.target]++;
                version = display.PlacementVersion; dirty = false;
            }
            return counts[index];
        }
    }
}

public sealed partial class ShopSession
{
    internal BlackLamp.DisplayCounts DisplayLampCounts { get; } = new();
}
