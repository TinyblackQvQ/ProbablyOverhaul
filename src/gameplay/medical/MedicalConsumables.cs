using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Medical;

internal static class MedicalConsumables
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.AppraisalProfiles, w => Immunivax.RegisterProfile(w));
        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            StockItem.Define(w, "salve", "Healing Salve", 80, "Items/items_medical", "salve", 2, 2, null, "medical");
            StockItem.Define(w, "pink_injector", "Pink Injector", 50, "Items/items_medical", "injector_pink", 4, 1,
                b => b.Add<IPlayerItemUse>(new NarcoticUse()), "medical", "narcotic", "substance");
            results.Get(BuiltInFlows.AppraisalProfiles).TryGet(StockItem.Item("large_purple_injector"), out var injectorProfile);
            var immunivax = StockItem.Define(w, "large_purple_injector", "Immunivax", 160, "Items/items_medical", "injector_purple_large", 4, 1, b =>
            {
                var dose = new Immunivax(injectorProfile); b.Add<IImmunivax>(dose); b.Add<IImmunivaxDetails>(dose); b.Add<IPlayerItemUse>(dose);
                b.Add<IItemAppraisal>(dose); b.Add<IInspectionLayers>(dose); b.Add<Items.IItemUnitValue>(dose); b.Add<IEditableItemLabel>(dose);
            }, "medical");
            var injectorTexts = w.Texts.ForSource(w.Source);
            var name = injectorTexts.Bind(immunivax.Id, "name", immunivax.DefaultName);
            var suffixes = new System.Collections.Generic.Dictionary<string,I18n.TextRef>();
            foreach (var status in new[] { "expired", "counterfeit", "unusable" })
                suffixes.Add(status, injectorTexts.Bind(new ResourceId("ps","localization","Mechanic"),"mech_suffix_" + status,"(" + status + ")"));
            immunivax.NameSource = item => suffixes.TryGetValue(item.Get<IItemAppraisal>().ClaimedState,out var suffix) ? name.Value + " " + suffix.Value : name.Value;
            StockItem.Define(w, "black_injector", "Synaprest", 350, "Items/items_medical", "injector_black", 4, 1,
                b => b.Add<IPlayerItemUse>(new UseSynaprest()), "medical", "luxury_item");
        });
    }
}
