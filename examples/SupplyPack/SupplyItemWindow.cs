using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace SupplyPack;

public static class SupplyItemWindow
{
    public static void Register(RegistrationPlan plan, string source)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            TextCatalog texts = items.Texts.ForSource(source);
            var uiId = new ResourceId(source, "ui", "ration");
            TextRef title = texts.Bind(uiId, "panel_title", "Ration Status");
            TextRef remaining = texts.Bind(uiId, "remaining", "Servings left: {0} / {1}");
            TextRef consume = texts.Bind(uiId, "consume", "Take One Serving");
            TextRef empty = texts.Bind(uiId, "empty", "Empty");

            items.SetWindowBuilder(
                SupplyIds.RationItem,
                item => RationWindowFactory.Build(item, title, remaining, consume, empty));
        });
    }
}
