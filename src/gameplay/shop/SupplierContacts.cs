using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class SupplierContacts
{
    internal static void Register(RegistrationPlan plan)
    {
        Contact("brewer", 200, 8815, "card_brewer", "red_imp_rep", "red_imp", "courrierRedImp", "beer", "beerCase", 1, 1, 400, 4, 4, 1450);
        Contact("chemist", 250, 3319, "card_chem", "ashish", "chem", "courrierChem", "chem", "dream_dust", 8, 8, 400, 4, 6, 1440);
        Contact("pharma", 300, 4615, "card_pharma", "dale", "pharma", "courrierPharma", "pharma", "pink_injector", 6, 5, 500, 7, 0, 2500);
        Contact("miner", 250, 56371, "card_mining", "caulson", "mining", "courrierMining", "mining", "common_ore", 8, 6, 350, 5, 5, 900);

        void Contact(string id, int price, int phone, string card, string speaker, string order, string visitor,
            string dialogue, string product, int samples, int units, int upgradeAt, int cooldown, int dividendDay, int sharePrice)
        {
            var access = new ResourceId("ps", "network_upgrade", id);
            var shares = new ResourceId("ps", "network_upgrade", id + "_shareholder");
            var productId = StockItem.Item(product);
            Action<ShopSession, IGameItem> pack = id == "brewer"
                ? (shop, box) => StockItem.Fill(shop.ItemFactory, box.Storage, "red_beer", 8) : null;
            plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
            {
                w.Register(new NetworkUpgradeDefinition(shares, w.Texts.Bind(shares, "title"), sharePrice, null, access));
                w.Register(new NetworkUpgradeDefinition(access, w.Texts.Bind(access, "title"), price, r => r.Add(StockItem.Item(card))));
            });
            string prefix = "supplier." + id + ".";
            string pending = prefix + "deliveryDay", spent = prefix + "spent", size = prefix + "size";
            var name = StoryVisit.Name("name_" + speaker);
            DialogueText Phone(string key, params object[] args) => new("PhoneDialogue", key, args);
            var contactId = new ResourceId("ps", "phone_contact", id);
            plan.OnRegister(BuiltInFlows.PhoneContacts, w => w.Register(new PhoneContactDefinition(contactId, phone, (shop, quickDial) =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                if (!shop.Get<NetworkAccount>().HasNetworkUpgrade(access) || shop.Player.Properties.GetOrDefault(ShopReputationProperties.SupplierBoycott) || flags.Get<bool>(prefix + "blocked")) return null;
                int wait = flags.Get<int>(prefix + "ready") - shop.Day;
                if (wait > 0) return new Conversation("wait", _ => new DialogueLine(name, Phone(id switch
                    { "brewer" => "red_imp_out2", "miner" => "caulson_cooldown3", _ => speaker + "_cooldown2" }, wait)));
                void Book(int orderSize)
                {
                    if (flags.Get<int>(pending) != 0) return;
                    flags.Set(prefix + "introduced", true);
                    flags.Set(size, orderSize);
                    flags.Set(pending, shop.Day + (orderSize == 2 ? 2 : 1));
                    flags.Set(prefix + "ready", shop.Day + cooldown);
                }
                if (!flags.Get<bool>(prefix + "introduced"))
                    return new Conversation("first", _ => new DialogueLine(name, Phone(speaker + "_intro1"), leave: () => Book(0)));
                return new Conversation(quickDial ? "order" : "greeting", key =>
                    key == "greeting" ? new DialogueLine(name, w.Texts.Bind(contactId, "greeting"), id == "pharma" ? "greeting2" : "order") :
                    key == "greeting2" ? new DialogueLine(name, w.Texts.Bind(contactId, "greeting2"), "order") :
                    key == "order" ? new DialogueLine(name, w.Texts.Bind(contactId, "prompt"), choices: new[] {
                    new DialogueChoice(Phone(order + "_order1", id == "brewer" ? 8 : units, 1), "ready", () => Book(1)),
                    new DialogueChoice(Phone(order + "_order2", id == "brewer" ? 16 : units * 2, 2), "ready", () => Book(2),
                        () => flags.Get<long>(spent) >= upgradeAt),
                    new DialogueChoice(Phone("end_call"), null) }) :
                    new DialogueLine(name, Phone(id == "brewer" ? "red_imp_rep4" : speaker + "_ready")));
            }) { DirectoryName = name, DirectoryCooldown = shop =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                return shop.Get<NetworkAccount>().HasNetworkUpgrade(access) && flags.Get<bool>(prefix + "introduced") && !flags.Get<bool>(prefix + "blocked")
                    ? Math.Max(0, flags.Get<int>(prefix + "ready") - shop.Day) : null;
            } }));
            for (int i = 0; i < 2; i++)
            {
                bool free = i == 0;
                string guest = visitor + (free ? "Free" : "");
                var market = new CustomerTrade((_, item) => id == "chemist" && item.Categories.Contains(StockItem.Category("chemical_supplies")) ?
                    TradeValue.Of(item) : null, _ => id == "chemist" ? 200 : null) { AllowsBargaining = false };
                new StoryVisit("supplier/" + guest, guest, speaker, (shop, _) =>
                {
                    var flags = shop.Player.Get<StoryFlags>();
                    int day = flags.Get<int>(pending);
                    return day > 0 && day <= shop.Day && (flags.Get<int>(size) == 0) == free;
                }, StoryVisit.Lines("name_" + (id == "brewer" ? "red_imp_courrier" : speaker), "dialog_courrier_" + dialogue + "_",
                    id == "miner" || id == "chemist" && !free ? 2 : 1), onArrival: (shop, _) =>
                {
                    var flags = shop.Player.Get<StoryFlags>();
                    shop.CurrentVisit.Data["orderSize"] = flags.Get<int>(size);
                    flags.Remove(pending);
                }, onEnd: (shop, _) =>
                {
                    int count = free ? samples : units * (int)shop.CurrentVisit.Data["orderSize"];
                    Action<IGameItem> prepare = pack == null ? null : box => pack(shop, box);
                    for (int j = 0; j < count; j++)
                        if (free) shop.GiveCounterItem(StockItem.Item(product), ShopArea.FrontCounter, prepare: prepare);
                        else shop.OfferCounterItem(productId, prepare);
                }, recurring: true, dismissable: true, trade: free ? null : market)
                    .Register(plan, id switch { "chemist" => CustomerPortraits.Fixed("maleBM3"), "pharma" => CustomerPortraits.BlackMarket, _ => CustomerPortraits.Fixed("courrier") },
                        configure: (shop, visit) => { if (!free) visit.Set<IWholesaleOffer>(new WholesaleOffer(shop.Get<NetworkAccount>().HasNetworkUpgrade(shares) ? 35 : 20)); });
            }
            plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","supplier/" + id + "/orders"),
                ShopSession.StoreScene, scope =>
                {
                    var shop = scope.Scene<ShopSession>();
                    var flags = shop.Player.Get<StoryFlags>();
                    var dividend = shop.Texts.Bind(shares, "dividend_report");
                    var supplierTitle = shop.Texts.Bind(access, "title");
                    scope.On(shop.ShutterOpened, morning =>
                    {
                        if (morning.Day % 7 != dividendDay || !shop.Get<NetworkAccount>().HasNetworkUpgrade(shares)) return;
                        for (int i = 0; i < units; i++)
                        {
                            var item = shop.ItemFactory.Create(productId);
                            try { pack?.Invoke(shop, item); shop.RestoreItem(item, ShopArea.FrontCounter); }
                            finally { if (!shop.FrontCounter.Owns(item)) item.Destroy(); }
                        }
                        shop.Get<ShopNightServices>().AddNightReportLine(dividend, supplierTitle);
                    });
                    scope.On(shop.TradeCompleted, trade =>
                    {
                        if (trade.Visit.Customer.Id == visitor && trade.Direction == TradeDirection.PlayerBuys)
                            flags.Set(spent, checked(flags.Get<long>(spent) + trade.Price));
                    });
                    if (id == "chemist") scope.On(shop.Get<CounterSecuritySession>().CounterActions, action =>
                    {
                        if (action.Customer.Customer.Id == visitor && action.Action == CounterAction.Report) flags.Set(prefix + "blocked", true);
                    });
                }, initiallyActive: true)));
        }
    }
}
