using System;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.NewGame;

internal static class OpeningSupplies
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            foreach (var id in new[] { "processed_food", "document", "storage", "art" })
                w.RegisterCategory(id);
            w.RegisterCategory("water_testing_strip").ShowInTooltip = false;
            w.RegisterCategory("dossier_item").ShowInTooltip = false;
            w.RegisterCategory("chemical_equipment").ShowInTooltip = false;
            w.RegisterCategory("gunsmith_supply").ShowInTooltip = false;
            w.RegisterCategory("tutorial_paper").ShowInTooltip = false;
            w.RegisterCategory("inspection_concealed").ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            Document("mentor_contract", "Mentor's Contract", 0, "deed", 2);
            Document("deed", "Property Deed", 0, "deed", 2);
            Document("hydroponic_guide", "Hydroponic Guide", 25, "book3", 3);
            Document("wine_book", "Winemaking Guide", 25, "book5", 3);
            Document("water_guide", "Water Guide", 25, "book1", 3);
            Predicate<IGameItem> In(string category)
            {
                var type = w.Categories.Get(Category(category));
                return item => item.Categories.Contains(type);
            }
            Predicate<IGameItem> Only(string key)
            {
                var type = Item(key);
                return item => item.Definition.Id.Equals(type);
            }
            var notebook = In("tutorial_paper");
            var medicine = In("medical"); var narcotic = In("narcotic");
            var chemical = In("chemical_supplies"); var waterSupply = In("water_purification_supply");
            var chemicalEquipment = In("chemical_equipment");
            var ammo = In("ammunition"); var firearm = In("firearm"); var attachment = In("gun_mod"); var frame = In("firearm_frame");
            var gunsmithSupply = In("gunsmith_supply");
            var securitySupply = In("security_supply");
            bool chemicals(IGameItem item) => item.TryGet<Chemistry.ILiquidContainer>(out _) || item.TryGet<Chemistry.IChemistryModule>(out _) ||
                chemical(item) || medicine(item) || narcotic(item) || waterSupply(item) || chemicalEquipment(item);
            bool gunSupplies(IGameItem item) => ammo(item) || firearm(item) || attachment(item) || frame(item) || gunsmithSupply(item) || securitySupply(item);
            RegisterMachineBays(w);
            Box(w, "tutorial_book", "Mentor's Handbook", 0, "Items/itematlas", 2, 3, 10, 10, notebook, false, "document", "dossier_item");
            StorageBayExpansion.Define(w, "storage_bay", "Storage Bay", 300, 3, 3, 10, 10, null, 2);
            Box(w, "nutrifruit_seed_packet", "Nutrifruit Seed Packet", 1, "Items/items_hydroponic_plant", 2, 2, 3, 3, In("seed"), false, "container", "storable_package");
            Box(w, "nutrient_tablet_container", "Nutrient Tablet Container", 1, "Items/items_hydroponic_plant", 1, 2, 1, 9, Only("nutrient_tablet"), false, "container", "storable_package");
            Box(w, "smuggler_bay", "Smuggler Bay", 250, "Items/items_ship", 3, 3, 5, 5, null, true, "storage", "inspection_concealed");
            var hiddenBay = DefineGrid(w, "smuggler_bay_mod", "Modified Smuggler Bay", 400, Art("smuggler_bay_mod"), 3, 3, 8, 8, null, (layout, b) =>
            {
                var grid = new ItemGridContainer(b.Factory, layout);
                grid.BindInventory(b);
                ShabbyItemCondition.AttachTo(b);
            }, "storage", "container", "retained_in_trash", "inspection_concealed");
            w.SetWindowBuilder(hiddenBay.Id, ItemInventoryWindow.FromItem);
            Define(w, "pack_condom", "Pack of Condoms", 35, Art("pack_condom"), 2, 3, null, "household_good");
            var charge = Define(w, "c4", "Breaching Charge", 250, Art("c4"), 3, 3, null, "weapon", "munition");
            Contraband.Mark(charge, w.Categories.Get(Category("contraband")), 3);
            Box(w, "smuggler_bay_mini", "Smuggler Bay Mini", 150, "Items/items_ship", 2, 2, 3, 3, null, true, "storage", "inspection_concealed");
            StorageBayExpansion.Define(w, "storage_bay_large", "Storage Bay Large", 850, 3, 3, 17, 10, null, 1);
            Box(w, "beerCase", "Beer Case", 1, "Items/beer_case", 5, 4, 8, 4, Only("red_beer"), false, "container", "substance", "alcohol", "brevage");
            StorageBayExpansion.Define(w, "storage_bay_chem", "Chemical Storage Bay", 400, 3, 3, 17, 10, chemicals, 2);
            StorageBayExpansion.Define(w, "storage_bay_gun", "Storage Bay Gun", 400, 3, 3, 17, 10, gunSupplies, 2);
            Box(w, "water_test_container", "Water Testing Kit", 1, "Items/items_amenities", 1, 2, 10, 2, In("water_testing_strip"), false, "household_good", "water_purification_supply");
            Box(w, "water_tablet_container", "Purification Tablet Container", 1, "Items/items_amenities", 1, 3, 1, 9, In("water_purification_tablet"), false, "household_good", "water_purification_supply");
            Define(w, "paper_towel", "Paper Towel", 35, "Items/items_amenities", "paper_towel", 2, 3, null, "household_good");
            Define(w, "shampoo", "Shampoo", 30, "Items/items_amenities", "shampoo", 2, 3, null, "household_good");
            Define(w, "bottled_water_premium", "Premium Bottled Water", 325, "Items/items_food", "water_bottle_full_premium", 1, 4, b => b.Add<IStolenGoods>(new ItemProvenance()), "luxury_item", "water");
            Define(w, "empty_beer_bottle", "Empty Beer Bottle", 5, "Items/items_food", "empty_beer_bottle", 1, 4, null, "junk");
            Define(w, "zerochew", "ZeroChew", 8, "Items/items_medical", "zerochew", 1, 1, null, "food", "household_good");
            Food("beis_icecream", "Beis Ice Cream", 40, "beis_icecream", 3, 2, 1500, false, "food", "treat");
            Food("li_eat_snackbar", "Li-Eat Snack Bar", 17, "li_eat_snackbar", 3, 1, 250, false, "treat", "food");
            Food("processed_milk", "Processed Milk", 16, "items_food_pilk_alt", 2, 3, 600, false, "processed_food", "brevage", "food");
            Define(w, "toothpaste", "Toothpaste", 15, "Items/items_amenities", "toothpaste", 3, 1, null, "household_good");
            Define(w, "toilet_paper", "Toilet Paper", 25, "Items/items_amenities", "toilet_paper", 2, 2, null, "household_good");
            Food("processed_cheese", "Processed Cheese", 20, "cheese", 2, 2, 450, false, "food", "processed_food");
            Food("processed_meat", "Processed Meat", 25, "processed_meat", 2, 2, 800, true, "food", "processed_food");
            var fat = new GroceryNutrition(1250, false, true);
            Define(w, "fat_meat", "Fatty Meat", 40, "Items/items_food", "fat_meat", 2, 2, b =>
            { b.Add<IItemCalories>(fat); b.Add<IAnimalFood>(fat); }, "food");
            Food("processed_juice", "Processed Juice", 14, "items_food_juice", 2, 3, 450, false, "food", "processed_food", "brevage");
            Food("cat_bar", "Cat Bar", 15, "cat_bar", 2, 2, 210, false, "treat", "food");
            var drink = new HydratingDrink(350);
            Define(w, "energy_drink", "Energy Drink", 18, "Items/items_food", "energy_drink", 1, 2,
                b => b.Add<IHydratingDrink>(drink), "treat", "brevage", "food");
            var pouch = new GroceryNutrition(450, false, false);
            Define(w, "galaxy_blend", "Galaxy Blend", 25, "Items/items_food", "juice_pouch", 2, 2, b =>
            {
                b.Add<IHydratingDrink>(drink); b.Add<IItemCalories>(pouch); b.Add<IAnimalFood>(pouch);
            }, "food", "processed_food");
            Define(w, "soda_red", "Red Soda", 15, "Items/items_food", "items_food_soda_red", 1, 2,
                b => b.Add<IHydratingDrink>(drink), "treat", "brevage", "food");
            Sign("food", "Food", "food", 2); Sign("household", "Household Goods", "household_good", 2); Sign("water", "Water", "water", 3);
            Sign("medical", "Medical", "medical", 2, 200);
            Sign("material", "Material", "material", 2);
            var tracks = new[] {
                ("Perseverance", "cassette5"), ("Datasphere", "cassette8"), ("High Stakes", "cassette6"),
                ("Stardust", "cassette9"), ("Afterglow", "cassette10"), ("Spaceflight", "cassette3"), ("Dark Matter", "cassette4"),
                ("A Bao A Qu", "cassette8b"), ("The Wailing", "cassette9b"), ("Long Star River", "cassette10b"),
                ("Deluge", "cassette11b"), ("Spellsinger Radio Edition", "cassette12b"), ("Golden Lotus", "cassette13b"),
                ("Junkyard Jockey", "cassette14b")
            };
            for (int i = 0; i < tracks.Length; i++)
            {
                var (label, sprite) = tracks[i];
                string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Tape(number, label, sprite, "", " (Pristine)", 150);
                Tape(number, label, sprite, "l", " (Damaged)", 70);
                Tape(number, label, sprite, "d", " (Corrupted)", 35);
            }

            void Document(string id, string name, int price, string sprite, int height)
            {
                var doc = Define(w, id, name, price, "Items/items_misc", sprite, 2, height, Read(id), "document", "dossier_item");
                w.SetWindowBuilder(doc.Id, ItemDocumentWindow.FromItem);

            }
            void Food(string id, string name, int value, string sprite, int width, int height, int kcal, bool cannedMeat, params string[] categories)
            {
                var food = new GroceryNutrition(kcal, cannedMeat, cannedMeat);
                Define(w, id, name, value, "Items/items_food", sprite, width, height, b =>
                { b.Add<IItemCalories>(food); b.Add<IAnimalFood>(food); }, categories);

            }
            void Sign(string id, string label, string category, int height, int value = 100)
            {
                var sign = new ShopSign(w.Categories.Get(Category(category)));
                var type = id switch { "medical" => "Med", "food" => "Food", "household" => "Household", "material" => "Material", _ => null };
                var invitation = type == null ? null : new SupplierSign(id, type);
                Define(w, "sign_" + id, label + " Sign", value, Art("sign_" + id), 2, height, b =>
                {
                    b.Add<IShopSign>(sign);
                    if (invitation != null) b.Add<IDisplayVisitor>(invitation);
                }, "dossier_item");
            }
            void Tape(string number, string label, string sprite, string suffix, string condition, int value)
            {
                var tape = new MusicCassette("track" + number + suffix);
                bool pristine = suffix.Length == 0;
                var def = Define(w, "cassette" + number + suffix, label + condition, value,
                    "Items/items_amenities", sprite, 2, 2, b => { b.Add<IMusicCassette>(tape); if (pristine) ShabbyItemCondition.AttachTo(b); },
                    pristine ? new[] { "art", "luxury_item" } : new[] { "art" });
                var texts = w.Texts.ForSource(def.Id.Source);
                var prefix = texts.Bind(def.Id, "prefix", "");
                var track = texts.Bind(def.Id, "track", label);
                var state = texts.Bind(def.Id, "condition", condition);
                // Publish the three translated parts and their result as a single immutable snapshot.
                Tuple<string,string,string,string> cached = null;
                def.NameSource = _ =>
                {
                    string heading = prefix.Value, current = track.Value, ending = state.Value;
                    var snapshot = System.Threading.Volatile.Read(ref cached);
                    if (snapshot != null && snapshot.Item1 == heading && snapshot.Item2 == current && snapshot.Item3 == ending)
                        return snapshot.Item4;
                    string result = heading + current + ending;
                    System.Threading.Volatile.Write(ref cached, Tuple.Create(heading, current, ending, result));
                    return result;
                };
            }
        });
    }

    private static void RegisterMachineBays(ItemWriter w)
    {
        var backpack = w.Categories.Get(Category("backpack"));
        var storage = w.Categories.Get(Category("storage"));
        var nestable = w.Categories.Get(Category("nestable_device"));
        var package = w.Categories.Get(Category("storable_package"));
        bool Accepts(IGameItem item) => !item.Categories.Contains(backpack) &&
            (!item.Categories.Contains(storage) || item.Categories.Contains(nestable) || item.Categories.Contains(package));

        const string atlas = "Items/items_tool2";
        var forms = Array.ConvertAll(new[] { 0, 1, 2, 3, 4 }, level => new ShopSpriteReference(atlas, "machine_bay" + level));
        Register("machine_bay", "Machine Bay", 300, 6, 8, "machine_bay0", forms);
        Register("machine_bay_ext", "Extended Machine Bay", 1200, 11, 14, "machine_bay_ext", null);

        void Register(string id, string name, int price, int columns, int rows, string sprite, ShopSpriteReference[] variants)
        {
            var bay = DefineGrid(w, id, name, price, new ShopSpriteReference(atlas, sprite), 4, 4, columns, rows, Accepts, (layout, b) =>
            {
                var grid = new ItemGridContainer(b.Factory, layout);
                grid.BindInventory(b);
                if (variants != null)
                    b.Add<IItemSpriteVariant>(new FarmArtwork(_ => variants[Math.Min(grid.ItemCount, variants.Length - 1)]));
            }, "storage", "container", "protected_property");
            w.SetWindowBuilder(bay.Id, ItemInventoryWindow.FromItem);
        }
    }

    private sealed class NotebookCover : IItemSpriteVariant
    {
        private static readonly ShopSpriteReference Empty = new("Items/itematlas", "tutorial_book");
        private static readonly ShopSpriteReference Full = new("Items/itematlas", "tutorial_book_full");
        private readonly ItemGridContainer pages;
        internal NotebookCover(ItemGridContainer pages) => this.pages = pages;
        public ShopSpriteReference Art => pages.HasContents ? Full : Empty;
    }

    private static Action<ItemBuilder> Read(string pages)
    {
        var document = new ReadableDocument(StockItem.Document(pages));
        return b => b.Add<ReadableDocument>(document);
    }

    private static ItemDefinition Box(ItemWriter w, string id, string label, int price, string atlas, int width, int height,
        int columns, int rows, Predicate<IGameItem> accepts, bool canBeShabby, params string[] categories)
    {
        var box = DefineGrid(w, id, label, price, new ShopSpriteReference(atlas, id == "beerCase" ? "beer_case_0" : id),
            width, height, columns, rows, accepts, (layout, b) =>
        {
            var grid = new ItemGridContainer(b.Factory, layout);
            grid.BindInventory(b);
            if (id == "tutorial_book") b.Add<IItemSpriteVariant>(new NotebookCover(grid));
            if (canBeShabby) ShabbyItemCondition.AttachTo(b);
        }, categories);
        w.SetWindowBuilder(box.Id, ItemInventoryWindow.FromItem);
        return box;
    }
}
