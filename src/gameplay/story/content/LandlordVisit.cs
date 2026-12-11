using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class LandlordVisit
{
    private static readonly DialogueText Name = StoryVisit.Name("name_the_landlord");
    internal static readonly Resources.ResourceId Grace = new("ps","network_upgrade","landlord_grace");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w => w.Register(new NetworkUpgradeDefinition(Grace,
            new DialogueText("NetworkUpgrade","network_LANDLORD_GRACE_title"),100)
            { RenewalDays = 15, RenewalCostMultiplier = 2 }));
        var merchant = OpeningSchedule.Customer("merchant");
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "shop/rent_day_merchant"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), day =>
                {
                    if (shop.GetLease() is { } lease && day.Day >= lease.DueDay && (day.Day - lease.DueDay) % 7 == 0 &&
                        !day.Contains(merchant)) day.TryEnqueue(new ShopVisit(merchant));
                });
            }, initiallyActive: true)));
        new StoryVisit("shop/rent", "landlord", "Landlord", (shop, _) => shop.GetLease() is { IsMortgaged:false } && shop.GetLease().Due(shop.Day),
            Build, recurring: true).Register(plan, CustomerPortraits.Fixed("landlord"));
        MortgageVisits.Register(plan);
    }

    private static DialogueLine Build(ShopSession shop, StoryEventScope scope, string key)
    {
        var lease = shop.GetLease();
        var visit = shop.CurrentVisit.Data;
        long price = shop.Get<ShopTenancy>().PropertyPrice;
        if (key == "1")
        {
            bool grace = shop.Get<NetworkAccount>().HasNetworkUpgrade(Grace);
            var choices = new List<DialogueChoice>
            {
                new(StoryVisit.Text("dialog_landlord_player_pay", lease.AmountDue), "paid", () =>
                {
                    visit["quoted"] = lease.AmountDue;
                    if (!lease.TryPay(shop.Player, shop.Day)) throw new InvalidOperationException("Rent is no longer payable.");
                }, () => lease.Due(shop.Day) && shop.Player.Get<IPlayerWallet>().Balance >= lease.AmountDue),
                new(StoryVisit.Text("dialog_landlord_player_nopay"), grace ? "defer" : "lose", () =>
                {
                    if (!lease.Defer(shop.Day)) throw new InvalidOperationException("The rent has been settled.");
                    if (grace) shop.Get<NetworkAccount>().TryConsumeNetworkUpgrade(Grace);
                })
            };
            if (shop.Player.Get<IPlayerWallet>().Balance >= price)
                choices.Add(new DialogueChoice(StoryVisit.Text("dialog_landlord_player_buyout", price), "buy", () =>
                {
                    if (!lease.Buy(shop.Player, shop.Day, price)) throw new InvalidOperationException("Purchase refused.");
                }, () => lease.Due(shop.Day) && shop.Player.Get<IPlayerWallet>().Balance >= price));
            return new DialogueLine(Name, StoryVisit.Text(grace ? "dialog_landlord_first_line_normal" : "dialog_landlord_first_line_grace"), choices: choices.ToArray());
        }
        return key switch
        {
            "paid" => new DialogueLine("PLAYER", StoryVisit.Text("dialog_landlord_player_pay", (long)visit["quoted"]), "paid1"),
            "paid1" => Line("rent_paid_1", "paid2", lease.AmountDue),
            "paid2" => Line("rent_paid_2"),
            "defer" => new DialogueLine("PLAYER", StoryVisit.Text("dialog_landlord_player_nopay"), "grace1"),
            "grace1" => Line("grace_1", "grace2"), "grace2" => Line("grace_2", "grace3"),
            "grace3" => Line("grace_3", "grace4"), "grace4" => Line("grace_4", "grace5"), "grace5" => Line("grace_5"),
            "lose" => new DialogueLine("PLAYER", StoryVisit.Text("dialog_landlord_player_nopay"), "lose1"),
            "lose1" => Line("no_grace_1", "lose2"),
            "lose2" => new DialogueLine(Name, StoryVisit.Text("dialog_landlord_no_grace_2"), leave: () => shop.Get<RunOutcome>().FinishRun("rent")),
            "buy" => new DialogueLine("PLAYER", StoryVisit.Text("dialog_landlord_player_buyout", price), "buy1"),
            "buy1" => Line("buyout_1", "buy2"), "buy2" => Line("buyout_2", "buy3"),
            "buy3" => new DialogueLine(Name, StoryVisit.Text("dialog_landlord_buyout_3"), "buy4")
                { Enter = () => shop.GiveCounterItem(ResourceId.Parse("ps::item/deed"), ShopArea.FrontCounter, nearCenter: true) },
            "buy4" => new DialogueLine(Name, StoryVisit.Text("dialog_landlord_buyout_4"), leave: () => shop.Get<RunOutcome>().FinishRun("buyout")),
            _ => throw new InvalidOperationException("Unknown landlord dialogue line " + key)
        };
    }
    private static DialogueLine Line(string key, string next = null, params object[] args) =>
        new(Name, StoryVisit.Text("dialog_landlord_" + key, args), next);
}
