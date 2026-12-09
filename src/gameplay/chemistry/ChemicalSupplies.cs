using ProbablyOverhaul.Agriculture;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Unpacks bulk chemical supply crates into individual reagent bottles inside the owning shop.</summary>
internal static class ChemicalSupplies
{
    private sealed class Unpacker : ItemComponent, IPlayerItemUse
    {
        private readonly DialogueText warning;
        private readonly Func<IItemFactory, IGameItem>[] contents;
        internal Unpacker(DialogueText warning, params Func<IItemFactory, IGameItem>[] contents)
        { this.warning = warning; this.contents = contents; }
        public DialogueText ActionName { get; } = ItemActionText.Unpack;
        public bool CanUse(Player player) => Owner?.Lifecycle == ItemLifecycle.Alive &&
            player.HeldItems.Contains(Owner) && SalvageContent.ShopHolder(Owner) is { Session: { } shop } grid && shop.CanUseHeldItem(Owner, grid);
        public bool TryUse(Player player)
        {
            var source = Owner;
            if (source?.Lifecycle != ItemLifecycle.Alive || !player.HeldItems.Contains(source) ||
                SalvageContent.ShopHolder(source) is not { Session: { } shop } grid || !shop.CanUseHeldItem(source, grid)) return false;
            var holder = source.ImmediateHolder();
            bool Unpack()
            {
                if (source.Lifecycle != ItemLifecycle.Alive || !player.HeldItems.Contains(source) ||
                    !ReferenceEquals(holder, source.ImmediateHolder()) || !shop.CanUseHeldItem(source, grid)) return false;

                var batch = new List<IGameItem>(contents.Length);
                try
                {
                    foreach (var make in contents) batch.Add(make(shop.ItemFactory));
                    source.Destroy();
                }
                catch
                {
                    foreach (var bottle in batch) bottle.Destroy();
                    throw;
                }

                // Free the crate's occupied cells before attempting each bottle in its direct holder.
                List<Exception> errors = null;
                foreach (var bottle in batch)
                {
                    try
                    {
                        if (holder is IItemStorageAccess storage)
                        {
                            int slot = storage.FindInput(bottle);
                            if (slot >= 0 && InventorySurface.PutWithoutReplacement(storage, bottle, slot)) continue;
                        }
                        else if (holder is ShopGrid direct && shop.Accepts(bottle, direct.Area) && direct.PlaceInFirstSpace(bottle)) continue;
                    }
                    catch (Exception error) { (errors ??= new()).Add(error); }
                    if (bottle.IsHeld()) continue;
                    try { shop.RestoreItem(bottle); }
                    catch (Exception error) { (errors ??= new()).Add(error); }
                }
                if (errors != null) throw new AggregateException("Chemical supply placement reported errors.", errors);
                return true;
            }
            return shop.Offers(static access => access.Reagents.Value) ? Unpack() : shop.RequestConfirmation(warning, Unpack);
        }
    }

    internal static void Register(ItemWriter writer, Func<ResourceId, string, string, string, TextRef> bind = null)
    {
        var chemicals = writer.Chemicals;
        var impurities = Array.ConvertAll(new[] { "chemical_contaminant", "physical_contaminant", "microbe", "heavy_metal" },
            id => chemicals.Get(new ResourceId("ps", "chemical", id)));
        var alcohol = chemicals.Get(new ResourceId("ps", "chemical", "alcohol"));
        var water = chemicals.Get(new ResourceId("ps", "chemical", "water"));
        var lipobond = chemicals.Get(new ResourceId("ps", "chemical", "lipobond_agent"));
        var acid = chemicals.Get(new ResourceId("ps", "chemical", "acid"));
        var baseChem = chemicals.Get(new ResourceId("ps", "chemical", "base"));
        var methylol = chemicals.Get(new ResourceId("ps", "chemical", "methylol"));
        var stabilizer = chemicals.Get(new ResourceId("ps", "chemical", "stabilizing_agent"));
        var reducer = chemicals.Get(new ResourceId("ps", "chemical", "reducing_agent"));
        var sulfur = chemicals.Get(new ResourceId("ps", "chemical", "sulfur"));
        var catalyticCulture = chemicals.Get(new ResourceId("ps", "chemical", "catalytic_culture"));
        var saltpeter = chemicals.Get(new ResourceId("ps", "chemical", "saltpeter"));

        var miniId = new ResourceId(writer.Source, "tooltip", "chem_mini_alcohol");
        var miniAlcoholName = bind?.Invoke(miniId, "name", "chem_mini_alcohol", "Mini Alcohol Bottle")
            ?? writer.Texts.ForSource(writer.Source).Bind(miniId, "name", "Mini Alcohol Bottle");

        IGameItem Bottle(IItemFactory factory, string id, int capacity, Action<GameLiquid, int> fillReagents, bool withImpurities = true, string customName = null, int minImpurityBps = 200, int maxImpurityBps = 800)
        {
            var item = factory.Create(StockItem.Item(id));
            try
            {
                if (customName != null) item.CustomName = customName;
                var liquid = new GameLiquid(chemicals);
                int impurityBudget = withImpurities ? (int)((long)capacity * GameplayRandom.Current.Next(minImpurityBps, maxImpurityBps + 1) / 10000L) : 0;
                fillReagents(liquid, capacity - impurityBudget);
                if (impurityBudget > 0)
                {
                    int remaining = impurityBudget;
                    for (int i = 0; i < impurities.Length; i++)
                    {
                        int part = i == impurities.Length - 1 ? remaining : GameplayRandom.Current.Next(0, remaining + 1);
                        if (part > 0) liquid.SetAmount(impurities[i], part);
                        remaining -= part;
                    }
                }
                item.Get<ILiquidContainer>().SetContents(liquid);
                return item;
            }
            catch { item.Destroy(); throw; }
        }

        IGameItem AlcoholBottle(IItemFactory factory) => Bottle(factory, "mini_bottle", 250_000, (l, _) =>
        {
            l.SetAmount(alcohol, 175_000);
            l.SetAmount(water, 75_000);
        }, withImpurities: false, customName: miniAlcoholName.Value);

        IGameItem SingleReagent(IItemFactory factory, string id, int capacity, Chemical reagent) =>
            Bottle(factory, id, capacity, (l, clean) => l.SetAmount(reagent, clean));

        IGameItem FantaPrecursor(IItemFactory factory) => Bottle(factory, "med_bottle_violet", 250_000, (l, clean) =>
        {
            int half = clean / 2;
            l.SetAmount(methylol, half);
            l.SetAmount(stabilizer, clean - half);
        });

        DialogueText warning = writer.Texts.Bind(new ResourceId(writer.Source, "interface", "chemical_supplies"), "unpack_warning");
        var common = new Func<IItemFactory, IGameItem>[]
        {
            AlcoholBottle, AlcoholBottle,
            f => SingleReagent(f, "med_bottle_small_pink", 150_000, lipobond),
            f => SingleReagent(f, "med_bottle_red", 250_000, acid),
            f => SingleReagent(f, "med_bottle_blue", 250_000, baseChem),
            f => Bottle(f, "med_bottle_sulfur", 250_000, (l, _) => l.SetAmount(sulfur, 250_000), withImpurities: false),
            f => SingleReagent(f, "med_bottle_catalytic_culture", 250_000, catalyticCulture)
        };
        var restricted = new Func<IItemFactory, IGameItem>[]
        {
            FantaPrecursor, FantaPrecursor,
            f => SingleReagent(f, "med_bottle_orange", 250_000, reducer),
            f => Bottle(f, "med_bottle_saltpeter", 150_000, (l, clean) => l.SetAmount(saltpeter, clean), minImpurityBps: 800, maxImpurityBps: 1200)
        };
        writer.Items.Get(StockItem.Item("common_chemical")).Extend(b => b.Add<IPlayerItemUse>(new Unpacker(warning, common)));
        writer.Items.Get(StockItem.Item("restricted_chemical")).Extend(b => b.Add<IPlayerItemUse>(new Unpacker(warning, restricted)));
    }
}
