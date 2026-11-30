using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class LunInspection
{
    private static readonly ShopArea[] SearchedAreas = { ShopArea.Storage, ShopArea.FrontCounter, ShopArea.Counter, ShopArea.DisplayCase };
    private static readonly DialogueText Lun = StoryVisit.Name("name_lun");

    internal static void Register(RegistrationPlan plan)
    {
        ItemCategoryDefinition narcotic = null;
        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
            narcotic = results.Get(BuiltInFlows.Categories).Get(ResourceId.Parse("ps::category/narcotic")));
        new StoryVisit("lun/inspection", "officerLunInspection", "Officer Lun", null, (shop, _, key) =>
        {
            switch (key)
            {
                case "1": return new DialogueLine(Lun, StoryVisit.Text("dialog_lun_inspect_1"), "2");
                case "2": return new DialogueLine(Lun, StoryVisit.Text("dialog_lun_inspect_2"), "3");
                case "3": return new DialogueLine(Lun, "...", "4");
                case "4": return new DialogueLine(Lun, "...", "result", () =>
                    shop.CurrentVisit.Data["confiscated"] = Search(shop, narcotic));
                case "result":
                    return shop.CurrentVisit.Data.Value<bool>("confiscated")
                        ? new DialogueLine(Lun, StoryVisit.Text("dialog_lun_inspect_drugs_1"), "leave")
                        : new DialogueLine(Lun, StoryVisit.Text("dialog_lun_inspect_clear"));
                case "leave": return new DialogueLine(Lun, StoryVisit.Text("dialog_lun_inspect_drugs_2"));
                default: throw new InvalidOperationException("Unknown Lun inspection line " + key);
            }
        }, dismissable: true).Register(plan, CustomerPortraits.Fixed("officer_lun"));
    }

    private static bool Search(ShopSession shop, ItemCategoryDefinition narcotic)
    {
        // REV13 inspects top-level items in these four holders once, after the second pause.
        List<IGameItem> found = null;
        foreach (var area in SearchedAreas)
            foreach (var placement in shop.GetGrid(area).Placed)
                if (placement.Item.Categories.Contains(narcotic))
                    (found ??= new List<IGameItem>()).Add(placement.Item);
        if (found == null) return false;
        foreach (var item in found) item.Destroy();
        return true;
    }
}
