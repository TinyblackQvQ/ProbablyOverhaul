using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Trading;

public interface IItemManufacturer : IItemComponent
{
    ResourceId Id { get; }
    TextRef Name { get; }
    string DisplayColor { get; }
}

public readonly struct ManufacturerMatchContext
{
    public ManufacturerDefinition Definition { get; }
    public ItemDefinition Item { get; }
    public bool Listed { get; }

    public ManufacturerMatchContext(ManufacturerDefinition definition, ItemDefinition item, bool listed)
    {
        Definition = definition;
        Item = item;
        Listed = listed;
    }
}

public sealed class ManufacturerDefinition : FunctionDefinition
{
    public string DisplayColor { get; set; }
    public HashSet<ResourceId> Items { get; } = new();
    public HandlerSlot<Func<ManufacturerMatchContext, bool>> MatchesHandler { get; }

    public ManufacturerDefinition(ResourceId id, string displayColor, params ResourceId[] items) : base(id)
    {
        DisplayColor = displayColor ?? "#ffffff";
        if (items != null)
            foreach (var item in items) Items.Add(item);
        MatchesHandler = DefineFunction<Func<ManufacturerMatchContext, bool>>(
            static ctx => ctx.Listed, "manufacturer/matches");
    }
}

public sealed class ItemManufacturer : IItemManufacturer, ISharableComponent
{
    public ResourceId Id { get; }
    public TextRef Name { get; }
    public string DisplayColor { get; }

    public ItemManufacturer(ResourceId id, TextRef name, string color)
    {
        Id = id;
        Name = name;
        DisplayColor = color;
    }
}

public sealed class ItemAcquisition : ItemComponent, IItemAcquisition, IOptionalItemStateComponent
{
    public long? LastPurchasePrice { get; private set; }
    public void RecordPurchase(long price)
    {
        if (price < 0) throw new ArgumentOutOfRangeException(nameof(price));
        if (LastPurchasePrice == price) return;
        LastPurchasePrice=price; MarkDataChanged();
    }
    private static readonly ResourceId state = new("ps","component","acquisition");
    public string StateKey => state.FullId;
    public int SchemaVersion => 1;
    public bool HasStoredState => LastPurchasePrice.HasValue;
    public JObject SaveData() => new() { ["price"]=LastPurchasePrice.Value };
    public void ReadData(JObject data,int version)
    {
        if (version != 1 || data["price"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid purchase price.");
        RecordPurchase((long)data["price"]);
    }
    public void ResetState() { if (HasStoredState) { LastPurchasePrice=null; MarkDataChanged(); } }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Manufacturers, RegisterVanillaManufacturers);
        plan.OnPostRegister(BuiltInFlows.Items, ApplyCatalog);
    }

    private static void RegisterVanillaManufacturers(DefinitionWriter<ManufacturerDefinition> writer)
    {
        void Make(string maker, string color, string ids)
        {
            var id = new ResourceId(writer.Source, "manufacturer", maker);
            var def = new ManufacturerDefinition(id, color);
            foreach (var key in ids.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                def.Items.Add(StockItem.Item(key));
            writer.Register(def);
        }

        Make("armada","#be514c","armor_vest_edc"); Make("ashvins","#548100","blue_blood_bag"); Make("blueshield","#007cb7","tazer");
        Make("carmicheal","#42a28b","bicarsole_pill_bottle chem_scanner fixalin_pill_bottle large_purple_injector ocutol_pill_bottle organ_transport_container oxycodone_pill_bottle phagimycin_pill phagimycin_pill_bottle smelling_salt zerochew pure_white_injector white_injector blood_red_injector pink_injector pink_alt_injector");
        Make("davre","#548100","aquascan cup_noodle processed_meat uv_filter water_tablet water_tablet_container water_test_container water_test_strip");
        Make("eminence","#93964a","current_converter energy_credit energy_credit_breeder energy_credit_dis energy_credit_ext energy_credit_hyp");
        Make("frontier","#548100","revolver revolver_long revolver_short revolver_short_tac");
        Make("georgio","#be514c","liquid_luck"); Make("vision","#429cbd","blue_injector red_injector");
        Make("meridian","#c07d7d","glock_receiver mag_10mm_smg mag_10mm_smg_box mag_10mm_smg_high short_stock shotgun smg stock");
        Make("mnsl","#be514c","pouch_general pouch_general_large pouch_hydration pouch_injector pouch_injector_large pouch_injector_large_double pouch_medical");
        Make("pastel","#a0b994","armor_lining black_injector bloomberry_seed box_tampon galaxy_blend kotton_fabric kotton_fiber kotton_seed nutrifruit nutrifruit_seed nutrifruit_seed_packet pack_condom packet_red_cigarette shampoo toothpaste");
        Make("republic","#429cbd","armor_titan10 armor_titan10h armor_titan10l armor_titan10s armor_titan9"); Make("republic_navy","#007cb7","stun_gun");
        Make("solana","#008952","neuroactive_perfume pheromone_perfume self_refilling_neuroactive_perfume skincare_cream");
        Make("spacer","#8397bb","beerCase caffeine_pill decker_smg decker_smg_frame double_barrel_shotgun fanta_pill grenade_ammo grenade_ammo_nl grenade_ammo_p grenade_ammo_s handmade_pistol handmade_pistol_frame heavy_handmade_pistol heavy_handmade_pistol_frame heavy_handmade_pistol_s heavy_pistol_ammo heavy_pistol_ammo_nl heavy_pistol_ammo_p printed_gun red_beer salve shotgun_ammo shotgun_ammo_nl shotgun_ammo_p small_pistol_ammo small_pistol_ammo_nl small_pistol_ammo_p stinger_smg stinger_smg_frame unlicensed_phagimycin_pill unlicensed_phagimycin_pill_bottle");
        static string Cassettes(int first,int last)
        {
            var ids = new List<string>();
            for (int track = first; track <= last; track++)
                foreach (var condition in new[] { "", "l", "d" }) ids.Add("cassette" + track + condition);
            return string.Join(" ",ids);
        }
        Make("alison","#429cbd",Cassettes(1,7)); Make("harvey_bee","#429cbd",Cassettes(8,14));
    }

    private static void ApplyCatalog(ItemWriter w)
    {
        var manufacturers = w.Results.Get(BuiltInFlows.Manufacturers);
        var entries = new List<(ManufacturerDefinition Definition, ItemManufacturer Component)>(manufacturers.Count);
        foreach (var def in manufacturers)
        {
            var label = new ItemManufacturer(def.Id, w.Texts.ForSource(def.Id.Source).Bind(def.Id, "name"), def.DisplayColor);
            entries.Add((def, label));
        }

        foreach (var item in ((ItemDefinitions)w.Items).Definitions)
        {
            item.Extend(b => { if (!b.TryGet<IItemAcquisition>(out _)) b.Add<IItemAcquisition>(new ItemAcquisition()); });
            foreach (var (def, component) in entries)
            {
                bool listed = def.Items.Contains(item.Id);
                if (!def.MatchesHandler.Value(new ManufacturerMatchContext(def, item, listed))) continue;
                item.Extend(b => { if (!b.TryGet<IItemManufacturer>(out _)) b.Add<IItemManufacturer>(component); });
                break;
            }
        }
    }
}
