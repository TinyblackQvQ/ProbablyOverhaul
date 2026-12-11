using ProbablyOverhaul.Dialogue;
using System.Collections;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator TabletVisitorNames()
    {
        var shop = Scene.Session;
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var visit = new ShopVisit(Id("customer/ll_gun_buyer"));
        shop.Get<ShopVisitQueue>().Enqueue(visit, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visit, "admit the lower-level workshop customer");
        var tablet = (ShopTradeWindow)Scene.Windows.Open(ShopWindows.Trade);
        var label = tablet.Surface.Find("Customer").GetComponent<TMP_Text>();
        const string nativeKey = "name_lower_level_citizen";
        string Name() => LocHelper.GetLocalizedClientName(nativeKey);
        Check(!shop.Get<ShopCounterTrade>().CanDiscussTrade && label.text == Name(), "non-tradable greeting shows the REV13 client name");

        var saved = LocHelper.GetCurrentLocaleCode();
        string next = saved == "fr" ? "en" : "fr";
        yield return LocHelper.SetLocale(next);
        while (shop.Texts.Locale != next) yield return null;
        yield return new WaitForEndOfFrame();
        bool translated = label.text == Name();
        yield return LocHelper.SetLocale(saved);
        while (shop.Texts.Locale != ProbablyOverhaul.I18n.I18n.NormalizeLocale(saved)) yield return null;
        yield return new WaitForEndOfFrame();
        Check(translated && label.text == Name(), "open tablet updates its TMP header on both locale switches");

        var order = visit.Get<ICounterCommission>();
        for (int i = 0; i < 6 && shop.Get<DialogueSession>().IsActive; i++) shop.Get<DialogueSession>().Advance();
        yield return new WaitForEndOfFrame();
        Check(shop.Get<ShopCounterTrade>().CanDiscussTrade && order.Pending && label.text == Name(), "pending commission shows the REV13 client name");
        shop.TryDismissCustomer();
        for (int i = 0; i < 6 && shop.Get<DialogueSession>().IsActive; i++) shop.Get<DialogueSession>().Advance();
        yield return new WaitForEndOfFrame();
        Check(shop.Get<ShopCounterTrade>().CanDiscussTrade && !order.Pending && label.text == Name(), "regular trade shows the REV13 client name");
        Scene.Windows.Close(ShopWindows.Trade);
        yield return EquipAtCounter();
        Check(shop.CurrentVisit == null, "holstering dismisses the workshop customer after their commission was declined");
    }
}
