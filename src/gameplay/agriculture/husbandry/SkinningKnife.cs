using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Agriculture;

internal sealed class SkinningKnife : IItemInfoProvider, ISharableComponent
{
    private static readonly ResourceId id = StockItem.Item("skinning_knife");
    private readonly TextRef tally;
    private SkinningKnife(TextRef tally) => this.tally = tally;

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            var info = new SkinningKnife(writer.Texts.Bind(id, "tally"));
            StockItem.Define(writer, id.Id, "Skinning Knife", 100, "Items/items_weapons_melee", "skinning_knife", 4, 1, b =>
            {
                b.Add<IItemTargetTool>(new StockBlade(b.Factory));
                b.Add<IItemInfoProvider>(info);
            }, "weapon", "melee_weapon");
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "husbandry/skinning_knife_reward"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.ShutterOpened, _ =>
                {
                    if (shop.Player.Get<PlayerProperties>().Get(HarvestLedger.Total) < 100) return;
                    shop.RestoreItem(shop.ItemFactory.Create(id), ShopArea.FrontCounter);
                    scope.Finish();
                });
            }, initiallyActive: true)));
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
    var item = context.Item;
        var player = item.Components.Possession?.Owner as Player ?? SalvageContent.ShopHolder(item)?.Session?.Player;
        if (player != null)
            output.Add(new ItemInfoEntry(tally.Format(player.Get<PlayerProperties>().Get(HarvestLedger.Total)), null, ItemHintStyle.Complete));
    }
}
