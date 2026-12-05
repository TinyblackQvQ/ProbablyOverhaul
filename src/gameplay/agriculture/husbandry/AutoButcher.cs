using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Agriculture;

public interface IAutoButcher : IItemComponent
{
    AnimalEnclosure Tray { get; }
    ButcherSettings CopySettings();
    void ApplySettings(ButcherSettings settings);
    event Action SettingsChanged;
    int LastCount { get; }
    int LastRoe { get; }
    void Run();
    bool TryDrop(IGameItem animal);
    int ButcherContents();
}

public class AutoButcher : ItemComponent, IAutoButcher, IItemDropTarget, IManualMachineAction, ILateNightProcessor, IItemStateComponent, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    public virtual bool Activate() => ButcherContents() != 0;
    protected readonly IItemFactory factory;
    private ButcherSettings settings = new();
    private bool busy;
    private readonly I18n.TextRef lastRun, lastRunRoe;
    private (int Count,int Roe,long Revision)? shown;
    private ItemInfoEntry info;
    public AutoButcher(IItemFactory factory, AnimalEnclosure tray,I18n.TextRef lastRun,I18n.TextRef lastRunRoe)
    {
        this.factory = factory;
        Tray = tray;
        this.lastRun = lastRun; this.lastRunRoe = lastRunRoe;
        OnDropItem = new ItemDropHandlers(this, TryDrop);
    }
    public AnimalEnclosure Tray { get; }
    public int LastCount { get; private set; }
    public int LastRoe { get; private set; }
    public virtual void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var key = (LastCount,LastRoe,lastRun.Revision);
        if (shown != key)
        {
            string text = LastRoe > 0 ? lastRunRoe.Format(LastCount,LastRoe) : lastRun.Format(LastCount);
            info = new ItemInfoEntry(text,null,Presentation.ItemHintStyle.Complete);
            shown = key;
        }
        output.Add(info);
    }
    public ButcherSettings CopySettings() => settings.Copy();
    public event Action SettingsChanged;
    public void ApplySettings(ButcherSettings settings)
    {
        Owner?.Runtime?.RequireMainThread();
        this.settings = settings?.Copy() ?? throw new ArgumentNullException(nameof(settings));
        SettingsChanged?.Invoke();
        MarkDataChanged();
    }
    public static bool Accepts(IGameItem item) => item.TryGet<IHarvestProduct>(out _) ||
        item.TryGet<IAnimalFood>(out var food) && food.Meat ||
        item.TryGet<IHarvestableStock>(out var stock) && stock.Dead ||
        item.TryGet<IAquaticStock>(out var roe) && roe.Form == FishForm.Roe;

    public void ProcessLateNight() => Run(false);
    public virtual void Run() => Run(true);
    private void Run(bool manual)
    {
        Owner.Runtime?.RequireMainThread();
        if (busy) return;
        var link = Owner.Slots();
        if (link == null) return;
        busy = true;
        try
        {
            var ledger = HarvestLedger.For(StockProcessing.OuterHolder(Owner));
            int count = 0, roe = 0;
            if (link.Holder is IItemOwnedComponent host && host.Owner?.TryGet<IButcherSocket>(out var socket) == true &&
                ReferenceEquals(link.GetSlot(socket.ButcherIndex).Item, Owner))
            {
                var area = socket.Enclosure;
                var receiver = settings.CutsToDispenser && socket.Habitat == StockHabitat.Water &&
                    host.Owner.TryGet<IInstalledFeedReceiver>(out var installed) ? installed.FeedReceiver : null;
                RunArea(area, socket.Habitat, receiver, ledger, ref count, ref roe);
            }
            else if (link.GridOf(Owner).HasValue)
            {
                var area = AnimalEnclosure.Of(Owner);
                RunArea(area, StockHabitat.Land, null, ledger, ref count, ref roe);
                RunArea(area, StockHabitat.Water, null, ledger, ref count, ref roe);
            }
            else return;
            if (manual && count > 0) ItemSound.Play(Owner, GameAudio.Blender);
            if (LastCount != count || LastRoe != roe)
            {
                LastCount = count; LastRoe = roe;
                MarkDataChanged();
            }
        }
        finally { busy = false; }
    }

    private void RunArea(AnimalEnclosure area, StockHabitat habitat, IFeedReceiver receiver, IAnimalHarvestLedger ledger,
        ref int count, ref int roeCount)
    {
        bool water = habitat == StockHabitat.Water;
        var rule = water ? settings.Water : settings.Land;
        if (rule.Mode == HarvestMode.Off && !(water && settings.CollectRoe)) return;
        var residents = area.Residents();
        if (water && settings.CollectRoe)
            foreach (var item in residents)
                if (item.TryGet<IAquaticStock>(out var roe) && roe.Form == FishForm.Roe &&
                    item.TryGet<IAquaticReproduction>(out var brood) && !brood.Fertilized)
                {
                    if (!area.TryTransfer(item, Tray)) break;
                    roeCount++;
                }
        if (rule.Mode == HarvestMode.Off) return;
        var harvest = new List<(IGameItem Item, IHarvestableStock Stock)>();
        var forced = new List<(IGameItem Item, IHarvestableStock Stock)>();
        var live = new List<(IGameItem Item, IHarvestableStock Stock, bool Protected, bool Candidate)>();
        foreach (var item in residents)
        {
            if (!item.TryGet<IHarvestableStock>(out var stock) || stock.Habitat != habitat) continue;
            bool protectedOne = Protected(item);
            if (stock.Dead)
            {
                if (!protectedOne && (!water || settings.FilletCarcasses)) harvest.Add((item, stock));
            }
            else if (!water && !protectedOne && item.TryGet<ILandHarvestTraits>(out var land) &&
                (settings.CullSick && land.Sick || settings.CullPrions && land.CarriesPrions))
                forced.Add((item, stock));
            else if (rule.Mode != HarvestMode.Carcasses)
                live.Add((item, stock, protectedOne, rule.Includes(stock, water)));
        }
        harvest.AddRange(forced);
        foreach (var species in live.GroupBy(entry => entry.Stock.Species))
        {
            int females = rule.KeepFemales, males = rule.KeepMales;
            var candidates = new List<(IGameItem Item, IHarvestableStock Stock)>();
            foreach (var e in species)
            {
                bool spare = e.Candidate && (water ? settings.SpareEggLayers && e.Item.TryGet<IEggLayer>(out var layer) && layer.IsEggLayer :
                    settings.SparePregnant && e.Item.TryGet<ILandHarvestTraits>(out var animal) && animal.Pregnant);
                if ((e.Protected && rule.CountProtected) || (!e.Protected && spare))
                {
                    if (e.Stock.Female) females--; else males--;
                }
                if (e.Candidate && !e.Protected && !spare) candidates.Add((e.Item, e.Stock));
            }
            // Select the youngest fertile keepers, then process remaining candidates in inventory order.
            var keepers = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            foreach (var e in candidates.OrderBy(e => e.Stock.Age))
            {
                if (!water && e.Item.TryGet<ILandHarvestTraits>(out var animal) && animal.Neutered) continue;
                if (e.Stock.Female ? females-- > 0 : males-- > 0) keepers.Add(e.Item);
            }
            foreach (var e in candidates) if (!keepers.Contains(e.Item)) harvest.Add(e);
        }
        foreach (var e in harvest)
            if (area.Contains(e.Item) && Process(e.Item, e.Stock, area, receiver, ledger)) count++;
    }

    private static bool Protected(IGameItem item) => item.TryGet<IHarvestProtection>(out var identity) && identity.Protected;
    private bool Process(IGameItem item, IHarvestableStock stock, AnimalEnclosure source, IFeedReceiver receiver, IAnimalHarvestLedger ledger)
    {
        if (!settings.StoreCarcasses) return StockProcessing.Cut(item, stock, factory, Tray, receiver, false, null, ledger);
        if (Tray.Contains(item)) return false;
        var grid = Tray.Grid;
        int rotation = item.Shape.Rotation;
        var from = source.Storage;
        from ??= item.Slots();
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                if (!Tray.Storage.CanPutGrid(item, grid, x, y, rotation)) continue;
                SlotPlacement previous = default;
                if (from != null && (!from.TryGetPlacement(item, out previous) || !from.TryExport(previous.MainIndex, out _))) return false;
                bool moved = false;
                try
                {
                    moved = Tray.Storage.TryPutGrid(item, grid, x, y, rotation);
                    if (moved && !stock.Dead) stock.Kill();
                    return moved;
                }
                finally
                {
                    if (!moved && from != null)
                    {
                        if (!previous.IsGrid) from.TryPutSingle(item, previous.MainIndex);
                        else
                        {
                            int slot = previous.OriginIndex - source.Grid.Start;
                            from.TryPutGrid(item, source.Grid, slot % source.Grid.Width, slot / source.Grid.Width, rotation);
                        }
                    }
                }
            }
        return false;
    }

    public bool TryDrop(IGameItem animal)
    {
        Owner.Runtime?.RequireMainThread();
        if (busy || !settings.DropOn || animal?.Lifecycle != ItemLifecycle.Alive || !animal.TryGet<IHarvestableStock>(out var stock)) return false;
        var owner = StockProcessing.OuterHolder(Owner);
        var from = StockProcessing.OuterHolder(animal);
        if (owner != null && from != null && !ReferenceEquals(owner, from) &&
            !(ShopAnimalAreas.For(owner) is { } world && ShopAnimalAreas.For(from) is { } other && world.RoamingAreas != null && world.RoamingAreas == other.RoamingAreas)) return false;
        busy = true;
        try
        {
            var cry = !stock.Dead && animal.TryGet<ILandHarvestTraits>(out var land) ? land.ButcherSound : null;
            if (!Process(animal, stock, AnimalEnclosure.Of(animal), null, HarvestLedger.For(owner))) return false;
            if (cry.HasValue) ItemSound.Play(Owner, cry.Value);
            ItemSound.Play(Owner, GameAudio.Blender);
            return true;
        }
        finally { busy = false; }
    }
    public int ButcherContents()
    {
        Owner.Runtime?.RequireMainThread();
        if (busy) return 0;
        busy = true;
        try
        {
            int count = 0;
            var holder = StockProcessing.OuterHolder(Owner);
            var ledger = HarvestLedger.For(holder);
            var overflow = ShopAnimalAreas.For(holder)?.OverflowAreas;
            foreach (var item in Tray.Residents())
                if (!Protected(item) && item.TryGet<IHarvestableStock>(out var stock) && stock.Dead &&
                    StockProcessing.Cut(item, stock, factory, Tray, null, false, overflow, ledger)) count++;
            if (count > 0) ItemSound.Play(Owner, GameAudio.Blender);
            return count;
        }
        finally { busy = false; }
    }
    public string StateKey => "probablystolen::component/auto_butcher";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["settings"] = JObject.FromObject(settings), ["last"] = LastCount, ["roe"] = LastRoe };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data["settings"] is not JObject values) throw new ArgumentException("Invalid butcher settings.");
        settings = values.ToObject<ButcherSettings>().Copy();
        LastCount = Math.Max(0, data.Value<int>("last")); LastRoe = Math.Max(0, data.Value<int>("roe"));
        SettingsChanged?.Invoke();
        MarkDataChanged();
    }
}
