using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Targets declare their own response to an equipped salvage tool.</summary>
public interface ISalvageTarget : IItemComponent
{
    bool CanSalvage(ResourceId tool, IGameItem source);
    bool TrySalvage(ResourceId tool, IGameItem source);
}

public interface ITurboPowerAdmission : IItemComponent { bool AllowsBoost { get; } }

internal static class SalvageContent
{
    internal static readonly ResourceId Screwdriver = StockItem.Item("screwdriver"), Cutter = StockItem.Item("wire_cutter"),
        Welder = StockItem.Item("welder"), Crowbar = StockItem.Item("crowbar");

    internal static void Register(RegistrationPlan plan)
    {
        ModuleStatReader.Register<IAlarmTransmitter>(plan, new("ps", "module_stat_reader", "alarm_transmitter"),
            static module => module.Contribution, priority: 10);
        plan.OnRegister(BuiltInFlows.NightServices, w =>
            w.Edit(w.Shop.Night.NormalItem).RegBefore(static (ref FunctionCall<(ShopSession Shop, IGameItem Item), System.ValueTuple> call) =>
            {
                var (shop, item) = call.Arguments;
                if (item.Lifecycle == ItemLifecycle.Alive && item.TryGet<IStolenGoods>(out var goods) &&
                    goods.IsStolen && goods.Heat > 0 && shop.Player.HeldItems.Contains(item))
                    goods.SetHeat(System.Math.Max(0, goods.Heat - 18));
            }));
        plan.OnRegister(BuiltInFlows.Categories,w => { w.RegisterCategory("lottery"); w.RegisterCategory("tool"); });
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            void Add(string id,string name,int price,string atlas,string sprite,int width,int height,Action<ItemBuilder> setup,params string[] tags)
            {
                StockItem.Define(w,id,name,price,atlas,sprite,width,height,setup,tags);
            }
            void Tool(string id,string name,int value,string sprite,int width,int height,params string[] tags) => Add(id,name,value,
                "Items/items_tool",sprite,width,height,b => b.Add<IItemTargetTool>(new SalvageTool()),tags);
            Tool("screwdriver","Screwdriver",25,"screwdriver_s",1,3,"tool","gunsmith_supply");
            Tool("welder","Welder",80,"welder_s",1,4,"tool");
            Tool("wire_cutter","Wire Cutter",40,"wirecutter",1,3,"tool");
            Add("crowbar","Crowbar",75,"Items/items_weapons_melee","crowbar",6,1,
                b => b.Add<IItemTargetTool>(new SalvageTool()),"tool","weapon","melee_weapon");
            SecurityAlarm.Register(w);
            NightDebris.Register(w);
            var toolNames = Array.ConvertAll(new[]{Crowbar,Cutter,Welder},id=>w.Texts.Bind(id,"name"));
            var fixedHint = w.Texts.Bind(ShopNightServices.Service("debris_removal"),"fixed");
            var debris = new ItemDefinition(StockItem.Item("debris_pile2"),b =>
            {
                b.Add<IItemShape>(new ItemShape(new ShapeGrid(5,5,new byte[] {
                    0,1,1,0,0, 1,1,1,1,0, 1,1,1,1,1, 1,1,1,1,1, 1,1,1,1,1 })));
                b.Add<ShopSpriteReference>(new ShopSpriteReference("Items/items_ship","debris_pile2"));
                var pile = new ToolDebris(b.Factory,toolNames,fixedHint);
                b.Add<IDebrisPile>(pile); b.Add<ISalvageTarget>(pile); b.Add<IShopFixture>(pile);
            }) { DefaultName = "Debris pile", DefaultUnitValue = 0 };
            debris.AddCategory(w.Categories.Get(StockItem.Category("protected_property")));
            w.Register(debris);
            var dressing = w.Categories.Get(StockItem.Category("wound_dressing"));
            Add("glass_shard","Glass Shard",2,"Items/items_weapons_melee","glass_shard",3,1,
                b => b.Add<IItemDropTarget>(new GlassShard(b.Factory, dressing)),"junk");
            Add("turbo_booster","Turbo Booster",35,"Items/items_tool","turbo_booster",3,2,
                b => { var tool = new Booster(); b.Add<ITurboBooster>(tool); b.Add<IItemTargetTool>(tool); },"tool");
            Add("module_extractor","Module Extractor",100,"Items/items_module","module_extractor",2,3,b =>
            {
                var extractor = new ModuleExtractor();
                b.Add<IItemTargetTool>(extractor); b.Add<IItemUnitValue>(extractor);
            },"tool");
            Add("cup_noodle","Cup Noodles",20,"Items/items_food","cup_noodle",3,2,b =>
            {
                var food = new GroceryNutrition(500,false,false);
                b.Add<IItemCalories>(food); b.Add<IAnimalFood>(food);
            },"food");
            void Alcohol(string id,string name,int price,int width,int strength,params string[] tags) => Add(id,name,price,
                "Items/items_food",id,width,4,b =>
                {
                    var drink = new StockDrink(strength,b.Factory);
                    b.Add<IDrinkableAlcohol>(drink); b.Add<IPlayerItemUse>(drink);
                    if (strength == 4) b.Add<IItemTargetTool>(new PourSpirit());
                },tags);
            Alcohol("red_beer","Red Beer",18,1,1,"substance","alcohol","brevage");
            Alcohol("nudka","Nudka",85,2,4,"alcohol","substance");
            var openHint=w.Texts.Bind(StockItem.Item("scratcher"),"open");
            var redeemHint=w.Texts.Bind(WeeklyLotteryContent.Ticket,"redeem");
            Add("scratcher","Scratch Ticket",20,"Items/items_misc","scratch",2,2,b =>
            {
                var ticket = new ScratchTicket(openHint,redeemHint);
                b.Add<IScratchTicket>(ticket); b.Add<IItemUnitValue>(ticket); b.Add<IItemWindow>(ticket); b.Add<IItemWindowHint>(ticket);
            },"lottery","document");
        });
    }

    private static bool TryReplaceConsumed(IGameItem original, IItemFactory factory, ResourceId product)
    {
        var next = factory.Create(product);
        try
        {
            next.Shape.Rotation = original.Shape.Rotation;
            if (!original.TryReplaceWith(next)) return false;
            original.Destroy();
            return true;
        }
        finally { if (!next.IsHeld()) next.Destroy(); }
    }

    internal static ShopGrid ShopHolder(IGameItem item)
    {
        return StockProcessing.OuterHolder(item) as ShopGrid;
    }

    private sealed class SalvageTool : ItemComponent,IItemTargetTool
    {
        public bool CanUseOn(IGameItem target) => target.TryGet<ISalvageTarget>(out var receiver) && receiver.CanSalvage(Owner.Definition.Id, Owner);
        public bool TryUseOn(IGameItem target) => target.TryGet<ISalvageTarget>(out var receiver) &&
            receiver.TrySalvage(Owner.Definition.Id,Owner);
    }

    internal sealed class RuinedModule : ItemComponent,ISalvageTarget
    {
        private readonly IItemFactory factory;
        internal RuinedModule(IItemFactory factory) => this.factory = factory;
        public bool CanSalvage(ResourceId tool, IGameItem source) => tool.Equals(Screwdriver) && ShopHolder(source) != null;
        public bool TrySalvage(ResourceId tool,IGameItem source)
        {
            var grid = ShopHolder(source);
            if (!tool.Equals(Screwdriver) || grid == null) return false;
            var batch = new List<IGameItem>();
            try { foreach (var id in new[] { "common_electronic","printer_plastic","junk" }) batch.Add(factory.Create(StockItem.Item(id))); }
            catch { foreach (var item in batch) item.Destroy(); throw; }
            Owner.Destroy();
            if (grid.Session != null) grid.Session.RestoreItems(batch);
            else foreach (var item in batch) grid.RestoreDetached(item);
            return true;
        }
    }
    private sealed class GlassShard : ItemComponent,IItemDropTarget
    {
        public ItemDropHandlers OnDropItem { get; }
        private readonly IItemFactory factory;
        private readonly ItemCategoryDefinition dressing;
        internal GlassShard(IItemFactory factory, ItemCategoryDefinition dressing)
        {
            this.factory = factory;
            this.dressing = dressing;
            OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
        }
        public bool AcceptsDrop(IGameItem item) => item != null && item.Categories.Contains(dressing);
        public bool TryDrop(IGameItem source)
        {
            return AcceptsDrop(source) && TryReplaceConsumed(Owner, factory, StockItem.Item("glass_shard_shiv"));
        }
    }
    private sealed class Booster : ItemComponent, ITurboBooster
    {
        public bool CanUseOn(IGameItem target)
        {
            var shop = ShopHolder(Owner)?.Session;
            return shop != null && TurboBoost.CheckTarget(Owner, target, item => !VisitTradeStock.Contains(shop.CurrentVisit, item),
                item => !item.TryGet<ITurboPowerAdmission>(out var supply) || supply.AllowsBoost).CanRun;
        }
        public bool TryUseOn(IGameItem target)
        {
            var shop = ShopHolder(Owner)?.Session;
            if (shop == null || !TurboBoost.TryProcessTarget(Owner,target,item => !VisitTradeStock.Contains(shop.CurrentVisit, item),
                item => !item.TryGet<ITurboPowerAdmission>(out var supply) || supply.AllowsBoost)) return false;
            Owner.Destroy(); return true;
        }
    }
    private sealed class ModuleExtractor : ItemComponent,IItemTargetTool,IItemUnitValue,IItemStateComponent
    {
        private int uses = 6;
        public long UnitValue => 40 + 10*uses;
        public bool CanUseOn(IGameItem target) => uses > 0 && target.TryGet<IModuleFastening>(out var fastening) && fastening.Stuck;
        public bool TryUseOn(IGameItem target)
        {
            if (uses == 0 || !target.TryGet<IModuleFastening>(out var attachment) || !attachment.Stuck) return false;
            attachment.Stuck = false; uses--; MarkDataChanged(); return true;
        }
        public string StateKey => "ps::component/module_extractor";
        public int SchemaVersion => 1;
        public JObject SaveData() => new() { ["uses"] = uses };
        public void ReadData(JObject data,int version)
        {
            int n = data.Value<int>("uses");
            if (version != 1 || (uint)n > 6) throw new ArgumentException("Invalid extractor uses.");
            uses = n; MarkDataChanged();
        }
    }
    private sealed class StockDrink : ItemComponent,IDrinkableAlcohol,IPlayerItemUse
    {
        private readonly int strength; private readonly IItemFactory factory;
        internal StockDrink(int strength,IItemFactory factory) { this.strength = strength; this.factory = factory; }
        public bool TryDrink(out int level)
        {
            level = strength;
            if (Owner.Lifecycle != ItemLifecycle.Alive) return false;
            if (strength == 1) return TryReplaceConsumed(Owner,factory,StockItem.Item("empty_beer_bottle"));
            Owner.Destroy(); return true;
        }
        public DialogueText ActionName => ItemActionText.Consume;
        public bool CanUse(Player player) => player.HeldItems.Contains(Owner) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.AlcoholDependence);
        public bool TryUse(Player player)
        {
            if (!CanUse(player) || !TryDrink(out var level)) return false;
            player.Get<PlayerProperties>().Set(ShopPlayerProperties.DaysSinceAlcoholUse, -level);
            return true;
        }
    }
    private sealed class PourSpirit : ItemComponent,IItemTargetTool
    {
        private static readonly (string Id,float Proportion)[] contaminants = { ("organic_waste",.2f),("microbe",.1f),
            ("physical_contaminant",.1f),("chemical_contaminant",.3f),("mineral",.15f),("heavy_metal",.15f) };
        public bool CanUseOn(IGameItem target) => target.TryGet<ILiquidContainer>(out var container) && target.TryGet<ILiquidCapacity>(out var capacity) &&
            capacity.Microlitres - container.Contents.Volume >= 750000;
        public bool TryUseOn(IGameItem target)
        {
            if (!target.TryGet<ILiquidContainer>(out var container) || !target.TryGet<ILiquidCapacity>(out var capacity) ||
                capacity.Microlitres-container.Contents.Volume < 750000) return false;
            var catalog = container.Contents.Catalog;
            var water = new GameLiquid(catalog,container.Contents.Temperature);
            int purity = 9800;
            for (int attempt=0; attempt<10; attempt++)
            {
                var rng = GameplayRandom.Current;
                int offset = (int)(-7.92*(Math.Log(Math.Max(1e-9,rng.NextDouble())) + Math.Log(Math.Max(1e-9,rng.NextDouble()))));
                if (offset <= 99) { purity += offset; break; }
            }
            int clean = (int)((412500L*purity+9999)/10000);
            water.SetAmount(catalog.Get(new ResourceId("ps","chemical","water")),clean);
            int waste = 412500-clean, remainder = waste;
            foreach (var (id,share) in contaminants)
            {
                int amount = (int)(waste*share);
                water.SetAmount(catalog.Get(new ResourceId("ps","chemical",id)),amount); remainder -= amount;
            }
            var organic = catalog.Get(new ResourceId("ps","chemical","organic_waste"));
            water.SetAmount(organic,water.GetAmount(organic)+remainder);
            Action wear = null;
            if (target.TryGet<IWaterFilterSocket>(out var inlet) && inlet.Filter != null)
                wear = inlet.Filter.Prepare(water,(chem,want) =>
                {
                    int available = water.GetAmount(chem), removed = Math.Clamp(want,0,available);
                    water.SetAmount(chem,available-removed); return removed;
                });
            water.SetAmount(catalog.Get(new ResourceId("ps","chemical","alcohol")),337500);
            return container.SetContents(LiquidThermodynamics.Mix(container.Contents,water),
                () => { wear?.Invoke(); Owner.Destroy(); return true; });
        }
    }
}
