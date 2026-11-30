using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Trading;

public interface IItemAcquisition : IItemComponent
{
    long? LastPurchasePrice { get; }
    void RecordPurchase(long price);
}

public interface IItemManufacturer : IItemComponent
{
    ResourceId Id { get; }
    TextRef Name { get; }
    string DisplayColor { get; }
}

internal sealed class ItemAcquisition : ItemComponent, IItemAcquisition, IOptionalItemStateComponent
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
    internal static void Register(RegistrationPlan plan) => plan.OnPostRegister(BuiltInFlows.Items,w =>
    {
        foreach (var item in ((ItemDefinitions)w.Items).Definitions)
            item.Extend(b => { if (!b.TryGet<IItemAcquisition>(out _)) b.Add<IItemAcquisition>(new ItemAcquisition()); });
        void Make(string maker,string color,string ids)
        {
            var id = new ResourceId("ps","manufacturer",maker);
            var label = new Manufacturer(id,w.Texts.Bind(id,"name"),color);
            foreach (var key in ids.Split(' '))
                if (w.Items.TryGet(StockItem.Item(key),out var definition))
                    definition.Extend(b => { if (!b.TryGet<IItemManufacturer>(out _)) b.Add<IItemManufacturer>(label); });
        }
        Make("ashvins","#548100","blue_blood_bag"); Make("blueshield","#007cb7","tazer");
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
        Make("spacer","#8397bb","beerCase caffeine_pill fanta_pill handmade_pistol handmade_pistol_frame heavy_handmade_pistol heavy_handmade_pistol_frame heavy_handmade_pistol_s heavy_pistol_ammo heavy_pistol_ammo_nl heavy_pistol_ammo_p printed_gun red_beer salve small_pistol_ammo small_pistol_ammo_nl small_pistol_ammo_p unlicensed_phagimycin_pill unlicensed_phagimycin_pill_bottle");
        static string Cassettes(int first,int last)
        {
            var ids = new System.Collections.Generic.List<string>();
            for (int track = first; track <= last; track++)
                foreach (var condition in new[] { "", "l", "d" }) ids.Add("cassette" + track + condition);
            return string.Join(" ",ids);
        }
        Make("alison","#429cbd",Cassettes(1,7)); Make("harvey_bee","#429cbd",Cassettes(8,14));
    });
    private sealed class Manufacturer : IItemManufacturer, ISharableComponent
    {
        public ResourceId Id { get; }
        public TextRef Name { get; }
        public string DisplayColor { get; }
        internal Manufacturer(ResourceId id,TextRef name,string color) { Id=id; Name=name; DisplayColor=color; }
    }
}
