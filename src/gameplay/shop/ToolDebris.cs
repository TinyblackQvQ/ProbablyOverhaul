using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal sealed class ToolDebris : ItemComponent, IDebrisPile, ISalvageTarget, IShopFixture, IItemStateComponent, IItemInfoProvider
{
    private readonly IItemFactory factory;
    public bool CanRelocate => false;
    private int used;
    private readonly I18n.TextRef[] toolNames;
    private readonly I18n.TextRef fixedHint;
    internal ToolDebris(IItemFactory factory,I18n.TextRef[] toolNames,I18n.TextRef fixedHint)
    { this.factory=factory; this.toolNames=toolNames; this.fixedHint=fixedHint; }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
        for(int i=0;i<toolNames.Length;i++)
        {
            bool done=(used & (1<<i))!=0;
            writer.Add(new ItemInfoEntry(done?"1/1":"0/1",toolNames[i].Value,done?Presentation.ItemHintStyle.Complete:Presentation.ItemHintStyle.Progress));
        }
        writer.Add(new ItemInfoEntry(fixedHint.Value,null,Presentation.ItemHintStyle.Muted));
    }
    private static (int Flag, string Material) Part(ResourceId tool) =>
        tool.Equals(SalvageContent.Crowbar) ? (1,"common_electronic") : tool.Equals(SalvageContent.Cutter) ? (2,"wire") :
        tool.Equals(SalvageContent.Welder) ? (4,"scrap_metal") : (0,null);
    public bool CanSalvage(ResourceId tool, IGameItem source)
    {
        int flag = Part(tool).Flag;
        return flag != 0 && (used & flag) == 0 && SalvageContent.ShopHolder(Owner)?.Session != null;
    }
    public bool TrySalvage(ResourceId tool,IGameItem source)
    {
        var grid = SalvageContent.ShopHolder(Owner);
        if (grid?.Session is not ShopSession shop) return false;
        var (flag,material) = Part(tool);
        if (flag == 0 || (used & flag) != 0) return false;
        var rewards = new List<IGameItem>();
        try
        {
            for (int i=0;i<3;i++) rewards.Add(factory.Create(StockItem.Item(material)));
            if ((used|flag) == 7)
            {
                var context = new ItemLootContext(factory,GameplayRandom.Current,shop.Day,shop.Get<RunOpening>().SkipIntro,
                    shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck));
                foreach (var table in new[] { DumpingGroundLoot.Key,DumpingGroundLoot.NonJunk })
                    for (int i=0;i<5;i++)
                    {
                        var item = shop.Catalog.Results.Get(ShopLoot.Tables)[table].Roll(context);
                        if (item != null) rewards.Add(item);
                    }
            }
        }
        catch { foreach (var item in rewards) item.Destroy(); throw; }
        used |= flag;
        source.Destroy();
        if (used == 7) Owner.Destroy(); else MarkDataChanged();
        shop.RestoreItems(rewards);
        return true;
    }
    public int SchemaVersion => 1;
    public string StateKey => "ps::component/tool_debris";
    public JObject SaveData() => new() { ["used"] = used };
    public void ReadData(JObject data,int version)
    {
        int flags = data.Value<int>("used");
        if (version != 1 || (uint)flags > 6) throw new ArgumentException("Invalid partially cleared debris.");
        used = flags; MarkDataChanged();
    }
}
