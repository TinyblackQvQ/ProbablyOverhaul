using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

internal static class ScavengingContent
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.OutingEvents, writer => writer.OnShopCreated(shop => shop.Set(new ScavengingConditions(shop))));
        var light = new ResourceId("ps", "outing_tool", "flashlight");
        RegisterTool("flashlight", light);
        RegisterMaterialTool("screwdriver", "nuts_metal", 100);
        RegisterMaterialTool("wire_cutter", "wire", 200);
        RegisterMaterialTool("welder", "scrap_metal", 300);

        void RegisterTool(string item, ResourceId kind) => plan.OnPostRegister(BuiltInFlows.Items, writer =>
        {
            if (writer.Items.TryGet(Gameplay.StockItem.Item(item), out var definition))
                definition.Extend(builder => builder.Add<OutingTool>(new OutingTool(kind)));
        });
        void RegisterMaterialTool(string item, string product, int order)
        {
            var kind = new ResourceId("ps", "outing_tool", item);
            var output = Gameplay.StockItem.Item(product);
            RegisterTool(item, kind);
            plan.OnPostRegister(BuiltInFlows.OutsideDestinations, writer =>
            {
                if (!writer.TryGet(OutingEvents.Dump, out var route) || route is not ScavengingDestination dump) return;
                writer.Edit(dump.ToolDrops).RegAfter((ref FunctionCall<SearchFind, ValueTuple> call) =>
                {
                    var find = call.Arguments;
                    if (find.Shop.Player.Get<ScavengingRisk>().HasTool(kind) && find.Random.Next(100) < 10)
                        find.DropItem(output);
                }, order);
            });
        }
        plan.OnRegister(PlayerPropertyRegistration.Flow, writer =>
        {
            writer.Define(ShopPlayerProperties.CanScavenge, true, static (a, b) => a && b);
            writer.Define(ScavengingRisk.Attempts, 5, static (a, b) => checked(a + b));
            writer.Define(ScavengingRisk.Searches, 0, static (a, b) => checked(a + b));
            writer.Define(ScavengingRisk.Multiplier, 1m, static (a, b) => checked(a * b),
                new Settings.SettingCodec<decimal>(Settings.SettingCodecs.Decimal.Write, Settings.SettingCodecs.Decimal.TryRead, value => value >= 0));
            writer.OnPlayerCreated(player =>
            {
                var rules = new ScavengingRisk(player);
                player.Set(rules);
                rules.BindRiskTool(light, .5m);
            });
        });
    }
}
