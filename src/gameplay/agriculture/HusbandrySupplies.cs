using System;
using ProbablyOverhaul.Shop;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using static ProbablyOverhaul.Agriculture.HusbandryContent;

namespace ProbablyOverhaul.Agriculture;

internal static class HusbandrySupplies
{
    internal static void Register(ItemWriter writer, Action<ItemDefinition, string> register)
    {
        void Feed(string id, string name, string sprite, bool industrial, int calories) =>
            StockItem.Define(writer, id, name, calories / (industrial ? 50 : 100), "Items/items_aquaculture", sprite, 2, 2, b =>
        {
            FishFeed feed = industrial ? new FishFeed(true, calories) : new PelletFeed(calories);
            if (!industrial)
            {
                var portions = new PelletPortionActions(b.Factory);
                b.Add<IPlayerItemUse>(portions);
                b.Add<IItemTargetTool>(portions);
            }
            b.Add<IItemCalories>(feed);
            b.Add<IPortionedFishFeed>(feed);
            b.Add<IItemUnitValue>(feed);
        });
        Feed("industrial_fish_feed", "Industrial Fish Feed", "fish_food2", true, 5000);
        Feed("gutterflow_pellet", "Gutterflow Pellet", "fish_food", false, 4000);
        var dispenserId = Item("livestock_feed_dispenser");
        var dispenserTexts = FeedDispenserTexts.Bind(writer.Texts.ForSource(writer.Source), dispenserId);
        var dispenser = new HusbandryEquipmentDefinition(dispenserId, (b, definition) =>
        {
            var grid = new EquipmentGrid(definition, b.Factory, 6, 4, FeedBlender.Accepts);
            var feeder = new LivestockFeedDispenser(dispenserTexts);
            var panel = FarmPanel.Create(() => grid.Area.Storage, () => grid, new FarmPanel.Section(grid.Area.Grid, "type_storage", sectionType: Shop.MachineSectionTypes.Storage));
            b.Add<Shop.IItemInventoryPanel>(panel);
            b.Add<Shop.IMachineSectionLayout>(panel);
            b.Add<IItemMachine>(grid);
            b.Add<IWorkstationAccess>(grid);
            b.Add<IItemContents>(grid);
            b.Add<IFeedDispenser>(feeder);
            b.Add<IFeedTarget>(feeder);
            b.Add<IFeedReceiver>(feeder);
            b.Add<IItemInfoProvider>(feeder);
            b.Add<LivestockFeedDispenser>(feeder);
            var blender = new FeedBlender(b.Factory, grid, feeder);
            b.Add<IFeedBlender>(blender); b.Add<IAutoFlushStorage>(blender); b.Add<IManualMachineAction>(blender);
        });
        dispenser.AddCategory(writer.Categories.Get(new ResourceId(writer.Source, "category", "allowed_in_cage")));
        FarmArtwork.Stock(dispenser, "Livestock Feed Dispenser", 300, "Items/items_husbandry", "animal_feeder");
        dispenser.AddCategory(writer.Categories.Get(StockItem.Category("machine")));
        register(dispenser, "feed_dispenser");
        writer.SetWindowBuilder(dispenser.Id, HusbandryWindows.Feeder);

        var butcherId = Item("auto_butcher");
        var lastRun = writer.Texts.ForSource(butcherId.Source).Bind(butcherId,"last_run","Last run: {0} butchered");
        var lastRunRoe = writer.Texts.ForSource(butcherId.Source).Bind(butcherId,"last_run_roe","Last run: {0} butchered, {1} roe collected");
        var butcher = new HusbandryEquipmentDefinition(butcherId, (b, definition) =>
        {
            var grid = new EquipmentGrid(definition, b.Factory, 10, 10, AutoButcher.Accepts);
            var controller = new AutoButcher(b.Factory, grid.Area,lastRun,lastRunRoe);
            var panel = FarmPanel.Create(() => grid.Area.Storage, () => grid, new FarmPanel.Section(grid.Area.Grid, "type_storage", sectionType: Shop.MachineSectionTypes.Storage));
            b.Add<Shop.IItemInventoryPanel>(panel);
            b.Add<Shop.IMachineSectionLayout>(panel);
            b.Add<IItemMachine>(grid);
            b.Add<IWorkstationAccess>(grid);
            b.Add<IManualMachineAction>(controller);
            b.Add<IItemContents>(grid);
            b.Add<IAutoButcher>(controller);
            b.Add<IItemDropTarget>(controller);
            b.Add<ILateNightProcessor>(controller);
        });
        FarmArtwork.Stock(butcher, "Auto Butcher", 400, "Items/items_tool2", "gibber");
        butcher.AddCategory(writer.Categories.Get(StockItem.Category("machine")));
        register(butcher, "auto_butcher");
        writer.SetWindowBuilder(butcher.Id, HusbandryWindows.Butcher);
        RegisterCuts(writer);
    }

    private static void RegisterCuts(ItemWriter writer)
    {
        var food = writer.Categories.Get(StockItem.Category("food"));
        void Cut(string id, string name, string sprite, int price, int width, int height, int kcal,
            bool land = false, bool route = true, bool luxury = false, bool scrap = false)
        {
            var definition = StockItem.Define(writer, id, name, price, land ? "Items/items_food" : "Items/items_aquaculture",
                sprite, width, height, b =>
            {
                MeatCut meat = land ? new LandMeatCut(kcal) : new MeatCut(kcal, route, scrap ? null : food);
                if (scrap) b.Add<IItemUnitValue>(new ScrapValue(meat));
                b.Add<MeatCut>(meat);
                b.Add<IHarvestProductState>(meat);
                b.Add<IHarvestProduct>(meat);
                b.Add<IItemCalories>(meat);
                b.Add<IAnimalFood>(meat);
                if (meat is ILivestockMeat animal) b.Add<ILivestockMeat>(animal);
            });
            if (!scrap) definition.AddCategory(food);
            if (luxury) definition.AddCategory(writer.Categories.Get(StockItem.Category("luxury_item")));
        }
        Cut("raw_meat", "Raw Meat", "raw_meat", 159, 3, 2, 1200, land: true);
        Cut("small_raw_meat", "Small Raw Meat", "small_raw_meat", 65, 2, 2, 550, land: true);
        Cut("morsel", "Morsel", "morsel", 30, 2, 1, 275, land: true);
        Cut("small_morsel", "Small Morsel", "morsel_small", 15, 1, 1, 140, land: true);
        Cut("large_fish_fillet", "Large Fish Fillet", "meat_fish_large4", 143, 3, 2, 900, luxury: true);
        Cut("fish_fillet", "Fish Fillet", "meat_fish4", 57, 2, 2, 400);
        Cut("small_fish_fillet", "Small Fish Fillet", "meat_fish_small4", 26, 2, 1, 200);
        Cut("tiny_fish_fillet", "Tiny Fish Fillet", "meat_fish_tiny4", 13, 1, 1, 100);
        Cut("eel_fillet", "Eel Fillet", "meat_eel_small", 136, 2, 1, 500, luxury: true);
        Cut("small_eel_fillet", "Small Eel Fillet", "meat_eel_tiny", 68, 1, 1, 250, luxury: true);
        Cut("fish_scrap", "Fish Scrap", "fishscrap", 4, 2, 1, 100, scrap: true);
        Cut("caviar", "Caviar", "caviar", 240, 2, 2, 225, route: false, luxury: true);
        Cut("sturgeon_roe", "Sturgeon Roe", "roe_sturgeon", 120, 1, 1, 225, route: false, luxury: true);
        var graft = StockItem.Define(writer, "tilapia_skin_graft", "Tilapia Skin Graft", 24, "Items/items_medical", "bandage_fish", 1, 2, b =>
        {
            b.Add<IHarvestProduct>(new SkinGraft());
        }, "medical", "wound_dressing");
        writer.SetSharedComponent<Medical.IDressingMaterial>(graft, new Medical.DressingMaterial(2));
    }

    private sealed class ScrapValue : IItemUnitValue
    {
        private readonly MeatCut meat;
        internal ScrapValue(MeatCut meat) { this.meat = meat; }
        public long UnitValue => Math.Max(1, (int)Math.Round((meat.Calories ?? 0) * .04));
    }

    private sealed class SkinGraft : IHarvestProduct, ISharableComponent
    {
        public bool RouteToFishFeed => false;
    }

    private sealed class PelletFeed : FishFeed, IPelletPortions
    {
        internal PelletFeed(int kcal) : base(false, kcal) { }
        public int MinimumSplitCalories => 1000;
        public ItemResourceReservation TryReserveCalories(int delta) => ReserveCalories(delta);
    }

    public class FishFeed : ItemComponent, IRefillableFishFeed, IItemUnitValue, IItemStateComponent
    {
        private readonly bool industrial;
        private readonly int maxCalories;
        private int left;
        private bool reserved;
        public FishFeed(bool industrial, int kcal) { this.industrial = industrial; maxCalories = Math.Max(0, kcal); left = maxCalories; }
        public bool IsIndustrial => industrial;
        public int MaxCalories => maxCalories;
        public int? Calories => left;
        public long UnitValue => left / (industrial ? 50 : 100);
        public void SetCalories(int kcal)
        {
            Owner?.Runtime?.RequireMainThread();
            if (reserved) throw new InvalidOperationException("Pellet calories are reserved.");
            int clamped = Math.Max(0, kcal);
            if (clamped == left) return;
            left = clamped;
            NotifyCalories();
        }
        protected ItemResourceReservation ReserveCalories(int delta)
        {
            Owner?.Runtime?.RequireMainThread();
            long next = (long)left + delta;
            if (reserved || delta == 0 || next < 0 || next > int.MaxValue || delta > 0 && next > maxCalories) return null;
            reserved = true;
            return new ItemResourceReservation(Math.Abs(delta), commit =>
            {
                if (commit) left = (int)next;
                reserved = false;
            }, NotifyCalories);
        }
        private void NotifyCalories()
        {
            if (left == 0 && Owner?.Lifecycle == ItemLifecycle.Alive) Owner.Destroy();
            else MarkDataChanged();
        }
        public int AddCalories(int amount, int? cap = null)
        {
            Owner?.Runtime?.RequireMainThread();
            if (reserved || amount <= 0) return 0;
            int limit = cap ?? maxCalories;
            int room = Math.Max(0, limit - left);
            int added = Math.Min(amount, room);
            if (added <= 0) return 0;
            left += added;
            MarkDataChanged();
            return added;
        }
        public FeedPortion Draw(int requested)
        {
            if (reserved) return new FeedPortion(0);
            int drawn = Math.Clamp(requested, 0, left);
            left -= drawn;
            if (left == 0) Owner.Destroy();
            else if (drawn > 0) MarkDataChanged();
            return industrial ? new FeedPortion(drawn, industrial: drawn) : new FeedPortion(drawn, pellets: drawn);
        }
        public string StateKey => "probablystolen::component/fish_feed";
        public int SchemaVersion => 1;
        public JObject SaveData() => new JObject { ["left"] = left };
        public void ReadData(JObject data, int version)
        {
            if (reserved) throw new InvalidOperationException("Pellet calories are reserved.");
            if (version != 1) throw new ArgumentException("Unknown fish feed state.");
            left = Math.Max(0, data.Value<int>("left"));
        }
    }
}
