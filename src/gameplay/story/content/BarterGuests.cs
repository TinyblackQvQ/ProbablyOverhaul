using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class BarterGuests
{
    private static readonly (int Chance, string Pack)[] addictExtras = {
        (8, "birth_control_pill birth_control_pill birth_control_pill"), (5, "wire_cutter screwdriver"), (5, "box_tampon"),
        (5, "c4"), (8, "kotton_fabric kotton_fabric"), (6, "system_module_efficiancy"), (6, "system_module_performance"),
        (6, "system_module_quality"), (3, "system_module_overclock"), (3, "system_module_eco"), (3, "system_module_fineness"),
        (1, "system_capped_neural_core"), (1, "advanced_flux_agent"), (1, "energy_credit_breeder"),
        (8, "common_medical common_medical"), (8, "common_chemical common_chemical"), (8, "combat_knife")
    };
    // The dialogue polls each button every frame. Subscribe only while this visit is alive and rebuild
    // the payable item once after the counter layout, item properties, or an item's ownership changes.
    private sealed class Payment : IHostComponentLifetime
    {
        private readonly ShopSession shop;
        private readonly Predicate<IGameItem> accepts;
        private readonly List<(IGameItem Item, IDisposable Ownership)> watched = new();
        private bool layoutDirty = true, dirty = true;
        private IGameItem current;
        internal Payment(ShopSession shop, Predicate<IGameItem> accepts)
        {
            this.shop = shop; this.accepts = accepts; shop.Counter.LayoutChanged += Layout;
        }
        internal IGameItem Current
        {
            get
            {
                if (layoutDirty)
                {
                    Clear();
                    foreach (var p in shop.Counter.Placed)
                    {
                        var it = p.Item;
                        it.Components.InformationChanged += Changed;
                        watched.Add((it,shop.Player.HeldItems.Observe(it,_=>Changed())));
                    }
                    layoutDirty = false;
                }
                if (dirty)
                {
                    current = null;
                    foreach (var entry in watched)
                        if (!shop.IsCustomerStock(entry.Item) && accepts(entry.Item)) { current=entry.Item; break; }
                    dirty = false;
                }
                return current;
            }
        }
        private void Layout() { layoutDirty = dirty = true; }
        private void Changed() => dirty = true;
        private void Clear()
        {
            foreach (var entry in watched) { entry.Item.Components.InformationChanged -= Changed; entry.Ownership.Dispose(); }
            watched.Clear();
        }
        public void OnRemoved() { shop.Counter.LayoutChanged -= Layout; Clear(); }
    }
    internal static void Register(RegistrationPlan plan)
    {
        Register("normalFoodBarter", false);
        Register("addictGeneralBarter", true);
        void Register(string guest, bool addict)
        {
            var id = OpeningSchedule.Customer(guest);
            var category = StockItem.Category(addict ? "narcotic" : "food");
            new StoryVisit("barter/" + guest, guest, "Scavenger", null, (shop, _, cursor) =>
            {
                var speaker = shop.Texts.Bind(id, "name");
                var visit = shop.CurrentVisit;
                var packs = (JArray)visit.Data["packs"];
                if (!visit.TryGet<Payment>(out var tender))
                {
                    tender = new Payment(shop, it => it.Categories.Contains(category) &&
                        (!addict || !it.TryGet<IFinishedChemical>(out var product) || product.EffectiveGrade <= 4));
                    visit.Set(tender);
                }
                if (cursor == "received") return new DialogueLine(speaker, shop.Texts.Bind(id, "accepted"));
                if (cursor == "offer")
                {
                    var choices = new List<DialogueChoice>();
                    foreach (JObject pack in packs)
                    {
                        var goods = ((JArray)pack["goods"]).Values<string>().Select(ResourceId.Parse).ToArray();
                        string label = string.Join(", ", goods.GroupBy(g => g)
                            .Select(g => shop.Texts.Bind(g.Key, "name").Value + " ×" + g.Count()));
                        if (pack.Value<int?>("charge") is int charge) label += " (" + charge + "%)";
                        if (pack.Value<string>("condition") is string condition)
                            label += " (" + shop.Texts.Bind(new ResourceId("ps","item","large_purple_injector"),condition).Value + ")";
                        choices.Add(new DialogueChoice(label, "received", () =>
                        {
                            var payment = tender.Current;
                            if (payment == null) return;
                            var rewards = new List<IGameItem>(goods.Length);
                            try
                            {
                                foreach (var resource in goods)
                                {
                                    var item = shop.ItemFactory.Create(resource);
                                    rewards.Add(item);
                                    if (pack.Value<int?>("charge") is int energy) item.Get<IItemPower>().TrySupply(100 - energy);
                                    if (pack.Value<string>("condition") is string state)
                                        item.Get<IImmunivax>().SetCondition(state == "expired" ? InjectorCondition.Expired : InjectorCondition.Genuine);
                                }
                                if (shop.TryAcceptBarterPayment(payment, Trading.TradeValue.Of(payment))) shop.RestoreItems(rewards, ShopArea.FrontCounter);
                            }
                            finally
                            {
                                foreach (var it in rewards) if (it.Lifecycle == ItemLifecycle.Alive && !it.IsHeld()) it.Destroy();
                            }
                        }, () => tender.Current != null));
                    }
                    return new DialogueLine(speaker, shop.Texts.Bind(id, "request").Format(shop.Texts.Bind(category, "name").Value), choices: choices.ToArray());
                }
                int n = int.Parse(cursor);
                return new DialogueLine(speaker, shop.Texts.Bind(id, "line_" + n), n == (addict ? 4 : 3) ? "offer" : (n + 1).ToString());
            }, onArrival: (shop, _) =>
            {
                var packs = new JArray();
                JObject Add(IEnumerable<ResourceId> items)
                {
                    var pack = new JObject { ["goods"] = new JArray(items.Select(resource => resource.FullId)) };
                    packs.Add(pack);
                    return pack;
                }
                JObject Bundle(string goods) => Add(goods.Split(' ').Select(StockItem.Item));
                if (addict)
                {
                    Bundle("wire wire wire"); Bundle("blood_bag blood_bag"); Bundle("glass_shard_shiv pipe_weapon box_cutter");
                    if (GameplayRandom.Current.Next(100) < 8)
                    {
                        var foods = new ResourceId[3];
                        for (int i = 0; i < foods.Length; i++)
                        {
                            using var food = shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(shop));
                            foods[i] = food.Definition.Id;
                        }
                        Add(foods);
                    }
                    if (GameplayRandom.Current.Next(100) < 7)
                        Bundle("energy_credit")["charge"] = GameplayRandom.Current.Next(50,101);
                    if (GameplayRandom.Current.Next(100) < 10) Bundle("large_purple_injector")["condition"] = "expired";
                    if (GameplayRandom.Current.Next(100) < 2) Bundle("large_purple_injector")["condition"] = "genuine";
                    foreach (var candidate in addictExtras)
                        if (GameplayRandom.Current.Next(100) < candidate.Chance) Bundle(candidate.Pack);
                }
                else
                {
                    Bundle("blood_bag blood_bag"); Bundle("scrap_metal scrap_metal scrap_metal"); Bundle("scratcher scratcher");
                }
                shop.CurrentVisit.Data["packs"] = packs;
            }, dismissable: true, recurring: true).Register(plan, CustomerPortraits.Scavenger);
        }
    }
}
