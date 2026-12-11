using ProbablyOverhaul.Agriculture;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static partial class WaterMerchants
{
    internal static readonly Resources.ResourceId OutingMerchant = OpeningSchedule.Customer("jackson_outside");
    internal static bool HasNetwork(ShopSession shop) => shop.Offers(static access => access.Water.Value);
    internal static IGameItem Sign(ShopSession shop)
    {
        foreach (var place in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (place.Item.TryGet<IShopSign>(out var sign) && sign.Advertises.Id.Equals(StockItem.Category("water"))) return place.Item;
        return null;
    }
    internal static string Supplier(ShopSession shop) => !HasNetwork(shop) ? "honestBadWaterSeller" : (shop.Day % 7) switch {
        1 or 5 => "waterCompany", 2 or 6 => "waterSellerScav", 4 => "waterHishonestSellerScav", _ => "honestBadWaterSeller" };
    private static int Draw(int low,int high) => GameplayRandom.Current.Next(low,high+1);
    private static bool Roll(int chance) => Draw(1,100) <= chance;
    internal static void Register(RegistrationPlan plan)
    {
        IItemRegistry catalog = null;
        ItemDefinition toolbox = null, reactor = null, firearmSign = null, heavySign = null;
        ItemDefinition furnace = null, labeler = null, guide = null, scanner = null, printer = null, fridge = null, analyser = null, genetics = null, desequencer = null;
        ItemDefinition magnifier = null, blueLabeler = null, ingotBook = null, satchel = null;
        ItemDefinition smallPack = null, mediumPack = null, largePack = null, storageBay = null, smugglerBay = null;
        ItemDefinition augScanner = null, projector = null, coordinator = null;
        var crateSupplies = new List<(CrateLockType Type, ItemDefinition Card, ItemDefinition Chip)>();
        ItemDefinition machineBay = null, extendedBay = null, largeStorage = null, recharger = null, blankCard = null;
        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
        {
            var items = catalog = results.Get(BuiltInFlows.Items);
            ItemDefinition Item(string id) => items.Get(StockItem.Item(id));
            toolbox = Item("toolbox"); reactor = Item("makeshift_reactor");
            firearmSign = items.Get(EquipmentSuppliers.Sign); heavySign = items.Get(EquipmentSuppliers.HeavySign);
            augScanner = items.Get(AugmentationContent.Scanner);
            projector = items.Get(Machines.MirageProjector.Id);
            coordinator = Item("storage_coordinator");
            furnace = Item("furnace"); ingotBook = Item("ingot_book");
            magnifier = Item("magnifier"); blueLabeler = Item("labeler_blue"); satchel = Item("satchel");
            smallPack = Item("backpack_small"); mediumPack = Item("backpack_medium"); largePack = Item("backpack_large");
            machineBay = Item("machine_bay"); extendedBay = Item("machine_bay_ext");
            largeStorage = Item("storage_bay_large"); recharger = Item("recharger");
            storageBay = Item("storage_bay"); smugglerBay = Item("smuggler_bay");
            items.TryGet(StockItem.Item("labeler"), out labeler);
            items.TryGet(StockItem.Item("water_guide"), out guide);
            items.TryGet(StockItem.Item("aquascan"), out scanner);
            items.TryGet(StockItem.Item("bottle_printer"), out printer);
            items.TryGet(StockItem.Item("fridge"), out fridge);
            analyser = items.Get(StockItem.Item("plant_analyser"));
            genetics = items.Get(StockItem.Item("gene_scanner"));
            desequencer = items.Get(StockItem.Item("desequencer"));
            blankCard = items.Get(StockItem.Item("blank_keycard"));
            foreach (var program in results.Get(BuiltInFlows.KeycardPrograms))
            {
                if (program.Access != null && items.TryGet(program.TargetKeycardId, out var card) &&
                    items.TryGet(program.ChipItemId, out var chip))
                    crateSupplies.Add((program.Access, card, chip));
            }
        });
        SupplierVisit("waterCompany","dialog_water_company_",3,20,25,Company);
        SupplierVisit("waterSellerScav","dialog_water_scav_",1,15,20,shop => RandomStock(shop,3,5));
        SupplierVisit("waterHishonestSellerScav","dialog_water_dishonest_",2,30,40,shop =>
        {
            Offer(shop,2);
            if (Roll(75)) Offer(shop,2);
            if (Roll(75)) Offer(shop,3,2);
            if (Roll(50)) Offer(shop,3,2);
            if (Roll(25)) Offer(shop,3,0);
            if (Roll(50)) Offer(shop,2);
        });
        SupplierVisit("honestBadWaterSeller",null,2,15,20,shop =>
        {
            bool ordinary = (bool)shop.CurrentVisit.Data["baseWater"];
            if (ordinary && !HasNetwork(shop))
            {
                int n = Draw(3,5);
                for (int i=0;i<n;i++) shop.OfferCounterItem(StockItem.Item("water_ration"));
                return;
            }
            int grade = ordinary ? 2 : 3;
            int count = ordinary ? Draw(1,2) : Draw(2,4);
            for (int i=0;i<count;i++) Offer(shop,grade);
            Offer(shop,grade,large:true);
        });

        CustomerTrade JacksonTrade(bool away) => new CustomerTrade((_,item)=> item.Categories.Contains(StockItem.Category("material")) || item.Definition.Id.Equals(StockItem.Item("system_module_corrupt")) ||
            item.Definition.Id.Equals(StockItem.Item("system_module_ruined")) ? Trading.TradeValue.Of(item) : (long?)null,
            shop => 50 + 2L*shop.Day + (shop.Offers(static access => access.JacksonExpanded.Value) ? 100 : 0) +
                (shop.Offers(static access => access.JacksonAdvanced.Value) ? 200 : 0), budgetConversionPercent:100, supplierMarkupPercent: s => (s.Difficulty?.InventorMarkup ?? 15) -
                    s.Player.Properties.GetOrDefault(ShopReputationProperties.InventorMarkupDiscount) +
                    (away ? (int)OutingEvents.Modifier(s, OutingEvents.Jackson, OutingEvents.Price) : 0)) { AllowsBargaining = false };
        void NormalStock(ShopSession shop, bool away)
        {
            var owned = shop.Player.HeldItems;
            void Stock(ItemDefinition item) { if (item != null && owned.Count(item) == 0) shop.OfferCounterItem(item.Id); }
            bool first = shop.Offers(static access => access.JacksonExpanded.Value);
            bool second = shop.Offers(static access => access.JacksonAdvanced.Value);
            Machines.HeavyEquipment.OfferReactor(shop, reactor);
            if (away)
            {
                Stock(satchel);
                int bonus = (first ? 10 : 0) + (second ? 20 : 0);
                if (owned.Count(largePack) == 0 && Roll(shop.Day - 30 + bonus)) Stock(largePack);
                else if (owned.Count(mediumPack) == 0 && Roll(shop.Day - 12 + bonus)) Stock(mediumPack);
                else if (owned.Count(smallPack) == 0 && Roll(2 * shop.Day + 10 + bonus)) Stock(smallPack);
            }

            if (shop.Day >= 10 && owned.Count(projector) == 0 && Roll(shop.Day))
                shop.OfferCounterItem(projector.Id, item => Machines.MirageProjector.InstallInstructions(shop.ItemFactory, item));
            var alarm = catalog.Get(StockItem.Item("security_alarm"));
            if (owned.Count(alarm) == 0 && Roll(66))
                shop.OfferCounterItem(alarm.Id, item => Machines.MachineInstructions.Install(shop.ItemFactory,item));
            if (owned.Count(storageBay) == 0 || Roll(25)) shop.OfferCounterItem(storageBay.Id);
            if (owned.Count(machineBay) == 0 || Roll(25)) shop.OfferCounterItem(machineBay.Id);
            if (Roll(owned.Count(recharger) > 0 ? 25 : 66)) shop.OfferCounterItem(recharger.Id);
            if (Roll(owned.Count(smugglerBay) > 0 ? 25 : 66)) shop.OfferCounterItem(smugglerBay.Id);
            if (owned.Count(furnace) == 0 || Roll(25)) OfferFurnace(shop);
            var recyclerId = Recycling.RecyclingContent.RecyclerId;
            if (catalog.TryGet(recyclerId, out var recyclerDef) && (owned.Count(recyclerDef) == 0 || Roll(25)))
                shop.OfferCounterItem(recyclerId, it => Machines.MachineInstructions.Install(shop.ItemFactory, it));
            if (fridge != null && (owned.Count(fridge) == 0 || Roll(25))) shop.OfferCounterItem(fridge.Id);
            bool hasDevice = owned.Count(desequencer) != 0;
            if (hasDevice || Roll(66))
            {
                if (!hasDevice || Roll(25)) shop.OfferCounterItem(desequencer.Id);
                if (!hasDevice) shop.OfferCounterItem(blankCard.Id);
                foreach (var (code, chance) in new[] { ("sec",hasDevice ? 10 : 5), ("cmd",hasDevice ? 5 : 2),
                    ("med",hasDevice ? 15 : 7), ("eng",hasDevice ? 15 : 7), ("ser",hasDevice ? 20 : 10) })
                    if (Roll(chance)) shop.OfferCounterItem(StockItem.Item("crypto_module_" + code));
                if (hasDevice) { shop.OfferCounterItem(blankCard.Id); shop.OfferCounterItem(blankCard.Id); }
            }
            if (Roll(75)) shop.OfferCounterItem(StockItem.Item("powerblock"));
            OfferConverters(shop);
            if (Roll(20)) shop.OfferCounterItem(StockItem.Item("alarm_module_transmitter"));
            if (Roll(20)) shop.OfferCounterItem(StockItem.Item("furnace_module_blast"));
            if (Roll(20)) shop.OfferCounterItem(StockItem.Item("furnace_module_junk"));
            OfferJacksonModules(shop, commonModules, 33);
            OfferJacksonModules(shop, advancedModules, 16);
            if (Roll(33)) OfferJacksonModule(shop,"node_medium");
            if (Roll(8)) shop.OfferCounterItem(StockItem.Item("energy_credit_breeder"));
            shop.OfferCounterItem(StockItem.Item("energy_credit_ext"));
            shop.OfferCounterItem(StockItem.Item("energy_credit"));
            shop.OfferCounterItem(StockItem.Item("energy_credit"), i => i.Get<Machines.IItemPower>().TrySupply(100));
            if (Roll(50)) shop.OfferCounterItem(StockItem.Item("energy_credit"));
            if (Roll(50)) Stock(catalog.Get(StockItem.Item("metal_scanner")));
            if (Roll(50)) Stock(catalog.Get(StockItem.Item("flashlight")));
            for (int threshold = 0; threshold <= 40; threshold += 20)
                if (shop.Day >= threshold && Roll(20)) shop.OfferCounterItem(StockItem.Item("module_bay_expansion_kit"));
            if (Roll(second ? 75 : first ? 45 : 15)) shop.OfferCounterItem(StorageBayExpansion.Kit);
            Stock(magnifier); Stock(labeler); Stock(blueLabeler); Stock(ingotBook);
            if (shop.Day >= 14 || shop.SkipIntro) Stock(toolbox);
            if (shop.Day > 14 && Roll(40)) Stock(coordinator);
            if (shop.Day >= 21) Machines.HeavyEquipment.OfferPair(shop);
            bool isFenceStart = shop.StartingScenarioId?.Equals(Perks.SpecialistRules.FenceScenario) == true;
            var repackagerId = Machines.RepackagerContent.ItemId;
            if ((first || second || isFenceStart) && catalog.TryGet(repackagerId, out var repackagerDef) && (owned.Count(repackagerDef) == 0 || Roll(25)))
                shop.OfferCounterItem(repackagerId);
            var hackedCardId = Manufacturing.HackedKeycardContent.ItemId;
            if ((first || second || isFenceStart) && catalog.TryGet(hackedCardId, out var hackedCardDef) && Roll(owned.Count(hackedCardDef) > 0 ? 8 : 33))
                shop.OfferCounterItem(hackedCardId);
            if (Roll(4)) shop.OfferCounterItem(StockItem.Item("module_extractor_advanced"));
            Stock(guide);
            var advChemGuide = catalog.Get(StockItem.Item("chemistry_guide_adv"));
            if ((shop.StartingScenarioId?.Equals(new Resources.ResourceId("ps", "scenario", "chemist")) == true ||
                shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Chemist)) &&
                !HasSupplementalItem(shop, advChemGuide.Id))
                Stock(advChemGuide);
            if (first || second || Salvage.RuinedMachineNetworkContent.GetRuinedMachineTier(shop) >= 1)
            {
                foreach (var toolId in Recycling.RecyclingContent.CompactorToolIds)
                    if (catalog.TryGet(toolId, out var toolDef) && (owned.Count(toolDef) == 0 || Roll(25)))
                        shop.OfferCounterItem(toolId);
                var deconstructorId = Recycling.RecyclingContent.DeconstructorId;
                if (catalog.TryGet(deconstructorId, out var deconstructorDef) && (owned.Count(deconstructorDef) == 0 || Roll(25)))
                    shop.OfferCounterItem(deconstructorId, it => Machines.MachineInstructions.Install(shop.ItemFactory, it));
            }
            var printer3dId = StockItem.Item("printer");
            bool ownsPrinter3d = catalog.TryGet(printer3dId, out var printer3dDef) && owned.Count(printer3dDef) > 0;
            bool offeredPrinter3d = false;
            if ((first || second || shop.Offers(static access => access.Wine.Value)) && printer3dDef != null && (!ownsPrinter3d || Roll(25)))
            {
                shop.OfferCounterItem(printer3dId, it => Machines.MachineInstructions.Install(shop.ItemFactory, it));
                offeredPrinter3d = true;
            }
            if (ownsPrinter3d || offeredPrinter3d)
            {
                foreach (var chipId in Recycling.RecyclingContent.GlassChipIds)
                    if (catalog.TryGet(chipId, out var chipDef) && (owned.Count(chipDef) == 0 || Roll(25)))
                        shop.OfferCounterItem(chipDef.Id);
                foreach (var chipId in FirearmLicensing.GetGuaranteedChipIds(shop))
                    if (catalog.TryGet(chipId, out var chipDef)) shop.OfferCounterItem(chipDef.Id);
            }
            foreach (var chipId in Reloading.ReloadNetworkContent.GetReloadingChipIds(shop))
                if (catalog.TryGet(chipId, out var chipDef) && (owned.Count(chipDef) == 0 || Roll(25))) shop.OfferCounterItem(chipDef.Id);
            if (ownsPrinter3d && Roll(8)) shop.OfferCounterItem(Manufacturing.ProgrammablePrintChipContent.ItemId);
            OfferNetworkEquipment(shop,catalog,first,second,scanner,printer,analyser,genetics);

            if (Roll(8)) OfferJacksonTape(shop);
            CassetteCatalog.RollUnownedCassetteForSale(shop, CassetteCatalog.InventorUnownedDamagedChance, CassetteCatalog.StateDamaged, GameplayRandom.Current);
            CassetteCatalog.RollUnownedCassetteForSale(shop, CassetteCatalog.InventorUnownedPristineChance, CassetteCatalog.StatePristine, GameplayRandom.Current);
            var story = shop.Player.Get<StoryFlags>();
            if (story.Get<bool>(ShopStoryContent.AugIntroduced) && !story.Get<bool>(AugmentationContent.Ended) && Roll(50)) Stock(augScanner);
            if (Roll(5)) shop.OfferCounterItem(StockItem.Item("mouse_trap"));
            foreach (var id in jacksonSigns) Stock(catalog.Get(StockItem.Item(id)));
            if (shop.Get<EquipmentSupplierAccess>().Application(1).Value) Stock(firearmSign);
            if (shop.Get<EquipmentSupplierAccess>().Application(3).Value) Stock(heavySign);
            if (Perks.SpecialistRules.CanGetBlackLamp(shop))
            {
                Stock(catalog.Get(StockItem.Item("black_lamp")));
                if (Roll(15 + (int)shop.Player.Reputation.ForFaction(FactionRanks.Market).Amount / 2)) shop.OfferCounterItem(StockItem.Item("black_lamp"));
            }
            if (Perks.SpecialistRules.CanInspectVisually(shop)) Stock(catalog.Get(StockItem.Item("cigarette_guide")));
            Stock(catalog.Get(StockItem.Item("cigarette_color")));
            if (shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
            { Stock(catalog.Get(StockItem.Item("stamp_guide"))); Stock(catalog.Get(StockItem.Item("logo_checker"))); }
            if (story.Get<bool>(InspectionSupplies.InjectorsIntroduced)) Stock(catalog.Get(StockItem.Item("injector_guide")));
            foreach (bool upgraded in new[] { false, true })
            {
                if (!(upgraded ? second : first)) continue;
                OfferJacksonModule(shop,"node_medium");
                OfferJacksonModules(shop,commonModules,100);
                if (upgraded) OfferJacksonModules(shop,advancedModules,100);
                if (Roll(20)) shop.OfferCounterItem(StockItem.Item("module_bay_expansion_kit"));
            }

            List<Manufacturing.IMultiLockKeycard> multiCards = null;
            bool CoveredByMultiCard(CrateLockType lockType)
            {
                if (multiCards == null)
                {
                    multiCards = new List<Manufacturing.IMultiLockKeycard>();
                    void Collect(IGameItem candidate)
                    {
                        if (candidate.TryGet<Manufacturing.IMultiLockKeycard>(out var multi) && !multiCards.Contains(multi))
                            multiCards.Add(multi);
                    }
                    foreach (var held in shop.OwnedItems()) Collect(held);
                    if (shop.IsOutside)
                        foreach (var carried in shop.OutingItems())
                            if (owned.Contains(carried)) Collect(carried);
                }
                for (int i = 0; i < multiCards.Count; i++)
                    if (multiCards[i].CanOpen(lockType)) return true;
                return false;
            }
            int missingCards = 0;
            foreach (var supply in crateSupplies)
            {
                int crates = owned.Count(supply.Type.SealedCrates);
                if (crates == 0 || owned.Count(supply.Card) != 0 || CoveredByMultiCard(supply.Type)) continue;
                missingCards += crates;
            }
            if (missingCards != 0)
            {
                Stock(desequencer);
                foreach (var supply in crateSupplies)
                    if (owned.Count(supply.Type.SealedCrates) != 0 && owned.Count(supply.Card) == 0 && !CoveredByMultiCard(supply.Type)) Stock(supply.Chip);
                for (int i = owned.Count(blankCard); i < missingCards; i++) shop.OfferCounterItem(blankCard.Id);
            }
        }

        void OfferFurnace(ShopSession shop, bool nearCenter = false) =>
            shop.OfferCounterItem(furnace.Id, item => Machines.MachineInstructions.Install(shop.ItemFactory,item), nearCenter);

        new StoryVisit("supplier/inventor_intro", "inventorIntro", "Dr. Jackson", null,
            StoryVisit.Lines("name_dr._jackson", "dialog_inventor_intro_", 11), onEnd: (shop, _) =>
            {
                shop.Player.Get<StoryFlags>().Set(ShopStoryContent.JacksonIntroduced, true);
                OfferFurnace(shop, nearCenter: true);
            }, trade: new CustomerTrade(supplierMarkupPercent: shop => -(shop.Difficulty?.FirstPurchaseDiscountPercent ?? 75))
                { AllowsBargaining = false, SupplierMarkupLabel = Trading.TradePriceReasons.FirstPurchase },
            assemble: visit => visit.Set<ITradeConversation>(new FurnacePurchase(visit, furnace))).Register(plan, CustomerPortraits.Fixed("inventor"));

        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var seller = CustomerDefinition.Invited(OutingMerchant, "Dr. Jackson", shop =>
            {
                bool special = shop.GetOutingEvents() != null && System.Linq.Enumerable.Any(shop.GetOutingEvents().ActiveOutings(shop, OutingEvents.Jackson),
                    e => e.Id.Equals(OutingEvents.Key("special_stock")));
                if (special) { Machines.HeavyEquipment.OfferReactor(shop, reactor); SpecialStock(shop); }
                else NormalStock(shop, away: true);
            });
            seller.LocalizedName = StoryVisit.Name("name_dr._jackson");
            seller.Trade = JacksonTrade(true);
            var equipment = new[] { StockItem.Category("machine"), StockItem.Category("module"), StockItem.Category("node") };
            var accounts = new CustomerBusinessStatistics(onPurchase: (ledger, day, receipt) =>
            {
                ledger.Record(BusinessStatEvent.JacksonPurchase, day, receipt.Price);
                if (Array.Exists(equipment, receipt.Item.Categories.Contains)) ledger.Record(BusinessStatEvent.JacksonEquipment, day);
            });
            seller.Extend(visit => visit.Set<ICustomerBusinessStatistics>(accounts));
            seller.Extend(CustomerPortraits.Fixed("inventor"));
            w.Register(seller);
        });
        bool BayAvailable(ShopSession shop, ItemDefinition bay, int first, int second, int third) =>
            shop.Player.HeldItems.Count(bay) switch { 0 => shop.Day >= first, 1 => shop.Day >= second, 2 => shop.Day >= third, _ => false };
        new StoryVisit("supplier/inventor_storage", "inventorStorage", "Dr. Jackson", (shop, scope) =>
        {
            if (shop.Day % 7 == 5 || shop.Player.Properties.GetOrDefault(ShopReputationProperties.SupplierBoycott) ||
                shop.Day < ((long?)scope.State["nextVisit"] ?? 0) || shop.Player.Credits < 850) return false;
            if (!BayAvailable(shop, largeStorage, 12, 40, 70) &&
                (shop.Player.Credits < 1200 || !BayAvailable(shop, extendedBay, 30, 55, 85))) return false;
            scope.State["nextVisit"] = (long)shop.Day + 10;
            return true;
        }, StoryVisit.Lines("name_dr._jackson", "dialog_inventor_storage_", 4, (line, shop, _) =>
        {
            if (line != 3) return;
            if (BayAvailable(shop, largeStorage, 12, 40, 70)) shop.OfferCounterItem(largeStorage.Id);
            if (BayAvailable(shop, extendedBay, 30, 55, 85)) shop.OfferCounterItem(extendedBay.Id);
        }), trade: new CustomerTrade(supplierMarkupPercent: shop => -shop.Player.Properties.GetOrDefault(ShopReputationProperties.InventorMarkupDiscount))
            { AllowsBargaining = false },
            dismissable: true, recurring: true).Register(plan, CustomerPortraits.Fixed("inventor"));

        new StoryVisit("supplier/inventor","inventor","Dr. Jackson",null,(shop,_,key) =>
        {
            int i = int.Parse(key);
            var data = shop.CurrentVisit.Data;
            string line = i == 1 ? "dialog_inventor_back" : i == 2 ? "dialog_inventor_greet_"+data["greeting"] : "dialog_inventor_offer_"+data["offer"];
            return new DialogueLine(StoryVisit.Name("name_dr._jackson"),StoryVisit.Text(line),i == 3 ? null : (i+1).ToString());
        },onArrival:(shop,_) => NormalStock(shop, away: false),trade:JacksonTrade(false),dismissable:true,recurring:true,assemble:visit =>
        {
            visit.Data["greeting"] ??= Draw(1,5); visit.Data["offer"] ??= Draw(1,5);
        }).Register(plan,CustomerPortraits.Fixed("inventor"));

        void SupplierVisit(string id,string prefix,int lines,int low,int high,Action<ShopSession> stock)
        {
            bool company = id == "waterCompany";
            string name = company ? "name_lower_levels_citizen" : "name_scav";
            new StoryVisit("supplier/"+id,id,company ? "Lower Levels Citizen" : "Scavenger",null,(shop,_,key) =>
            {
                int i = int.Parse(key);
                string text = prefix ?? ((bool)shop.CurrentVisit.Data["baseWater"] ? "dialog_water_honest_base_" : "dialog_water_honest_ghost_");
                return new DialogueLine(StoryVisit.Name(name),StoryVisit.Text(text+i),i == lines ? null : (i+1).ToString(),
                    i == lines ? () => stock(shop) : null);
            },trade:new CustomerTrade(),dismissable:true,recurring:true,assemble:visit =>
            {
                if (prefix == null) visit.Data["baseWater"] ??= Roll(75);
                visit.Data["discount"] ??= Draw(low,high);
                visit.Set<IWholesaleOffer>(new WholesaleOffer((int)visit.Data["discount"]));
            }).Register(plan,company ? CustomerPortraits.Citizen : CustomerPortraits.Scavenger);
        }
    }

    private sealed class FurnacePurchase : ITradeConversation
    {
        private const string lineKey = "furnace.receiptLine";
        private readonly ShopVisit visit;
        private readonly ItemDefinition furnace;
        internal FurnacePurchase(ShopVisit visit, ItemDefinition furnace) { this.visit = visit; this.furnace = furnace; }

        public void Accepted(ShopSession shop, TradeDirection direction)
        {
            if (direction != TradeDirection.PlayerBuys || visit.Data[lineKey] != null) return;
            visit.Data[lineKey] = 1;
            Resume(shop);
        }

        public void Resume(ShopSession shop)
        {
            if (shop.CurrentVisit != visit || shop.Conversation.IsActive || visit.Data[lineKey] == null) return;
            var speaker = StoryVisit.Name("name_dr._jackson");
            shop.Conversation.Open(new Conversation(visit.Data[lineKey].ToString(), key =>
            {
                int line = int.Parse(key, System.Globalization.CultureInfo.InvariantCulture);
                return new DialogueLine(speaker, StoryVisit.Text("dialog_inventor_accept_" + key),
                    line == 6 ? null : (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), () =>
                    {
                        if (line == 2)
                        {
                            var battery = shop.ItemFactory.Create(StockItem.Item("energy_credit"));
                            battery.Get<Machines.IItemPower>().TrySupply(50);
                            shop.RestoreItem(battery, ShopArea.FrontCounter);
                            if (shop.Player.HeldItems.Count(furnace) > 0)
                                foreach (var id in new[] { "ingot_book", "flux_agent", "flux_agent" })
                                    shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item(id)), ShopArea.FrontCounter);
                        }
                        if (line == 6) visit.Data.Remove(lineKey);
                        else visit.Data[lineKey] = line + 1;
                    });
            }), () => shop.TryDismissCustomer());
        }
    }

    private static bool HasSupplementalItem(ShopSession shop, Resources.ResourceId itemId)
    {
        bool found = false;
        shop.CollectStoredPlayerItems(item => { if (item.Definition.Id.Equals(itemId)) found = true; });
        return found;
    }

    private static void Offer(ShopSession shop,int grade,int? advertised = null,bool large = false)
    {
        int? claim = advertised switch { 0=>Draw(9990,9999),1=>Draw(9900,9989),2=>Draw(9800,9899),_=>null };
        shop.OfferCounterItem(StockItem.Item(large ? "large_bottled_water" : "bottled_water"),
            item => WaterStock.Fill(item,grade,grade == 3 && advertised == 2,claim));
    }
    private static void OfferConverters(ShopSession shop)
    {
        int count = 1 + (shop.Offers(static access => access.JacksonExpanded.Value) ? 1 : 0)
            + (shop.Offers(static access => access.JacksonAdvanced.Value) ? 1 : 0);
        for (int i = 0; i < count; i++) shop.OfferCounterItem(StockItem.Item("current_converter"));
    }

    private static void SpecialStock(ShopSession shop)
    {
        void Offer(string id, int count)
        {
            for (int i = 0; i < count; i++) shop.OfferCounterItem(StockItem.Item(id));
        }
        Offer("machine_bay_ext", 1);
        Offer("storage_bay_large", 1);
        Offer("energy_credit_breeder", 2);
        Offer("energy_credit_dis", 2);
        OfferConverters(shop);
        if (shop.Day >= 21) { Machines.HeavyEquipment.OfferPair(shop); Machines.HeavyEquipment.OfferPair(shop); }
        foreach (var code in new[] { "cmd", "eng", "med", "sec", "ser" }) Offer("crypto_module_" + code, 1);
        Offer("module_bay_expansion_kit", 2); Offer("module_extractor_advanced", 1);
        Offer("advanced_flux_agent", 1); Offer("turbo_booster_adv", 2);
        Offer("module_programmer", 1); Offer("hacked_blank_keycard", 1);
        if (shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(StockItem.Item("printer"), out var specialPrinterDef) &&
            shop.Player.HeldItems.Count(specialPrinterDef) > 0)
            Offer("programmable_printer_chip", 1);
        foreach (var id in new[] { "node_medium", "system_module_performance", "system_module_efficiancy", "system_module_quality",
            "system_module_overclock", "system_module_eco", "system_module_fineness" })
            for (int i = 0; i < 5; i++) OfferJacksonModule(shop,id);
    }

    private static void RandomStock(ShopSession shop,int minimum,int maximum)
    {
        int count = Draw(minimum,maximum);
        for (int i=0;i<count;i++)
        {
            int draw = Draw(1,80);
            if (draw <= 30) Offer(shop,2);
            else if (draw <= 50) Offer(shop,3);
            else if (draw <= 60) Offer(shop,4);
            else if (draw <= 70) Offer(shop,3,2);
            else Offer(shop,2,1);
        }
    }
    private static void Company(ShopSession shop)
    {
        RandomStock(shop,1,2);
        if (Roll(15)) Offer(shop,3,2);
        if (Roll(50)) Offer(shop,2,large:true);
        if (Roll(10)) Offer(shop,3,2,true);
        RandomStock(shop,1,2);
    }
}
