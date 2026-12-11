using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System.Collections;
using System.Reflection;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator ArrestEscort()
    {
        static object Field(object owner, string name) => owner.GetType()
            .GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);
        var shop = Scene.Session;
        var visuals = (ShopViewResources)Field(Scene, "visuals");
        var lead = (CounterVisitorActor)Field(visuals.Arrest, "lead");
        var native = Object.FindObjectOfType<StoreUIManager>(true);
        float duration = (float)Field(native.secGameObject.GetComponent("DOTweenPath"), "duration");
        var wanted = new ShopVisit(Id("customer/lunCriminel"));
        shop.Get<ShopVisitQueue>().Enqueue(wanted, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == wanted, "admit the secretly wanted visitor");
        shop.Get<DialogueSession>().Close();
        long balance = shop.Player.Get<IPlayerWallet>().Balance;
        Check(shop.Get<CounterSecuritySession>().TryAct(shop.Player,wanted,CounterAction.Report), "report the visitor");
        float deadline = Time.time + duration + 5;
        while (!lead.AtCounter && Time.time < deadline) yield return null;
        Check(lead.AtCounter && lead.enabled && visuals.ArrestArtwork.Partner.enabled &&
            shop.Player.Get<IPlayerWallet>().Balance == balance, "both report officers enter before the reward");
        var approach = Field(lead, "tween");
        Vector3 counter = lead.transform.position;
        for (int i = 0; i < 15 && shop.Get<DialogueSession>().IsActive; ++i) shop.Get<DialogueSession>().Advance();
        yield return new WaitForEndOfFrame();
        Check(visuals.Arrest.Escorting && ReferenceEquals(approach, Field(lead, "tween")) &&
            (bool)Field(approach,"isBackwards"), "officer reverses the running entrance tween");
        float start = Time.time;
        yield return new WaitForSeconds(duration * .5f);
        Check(shop.CurrentVisit == wanted && shop.Player.Get<IPlayerWallet>().Balance == balance && lead.transform.position != counter,
            "officer is still walking and no reward has arrived halfway through the authored path");
        deadline = start + duration + 3;
        while (shop.CurrentVisit == wanted && Time.time < deadline) yield return null;
        Check(shop.CurrentVisit == null && shop.Player.Get<IPlayerWallet>().Balance == balance + 150,
            "officer exit pays the reward at the end of the authored path");
    }
}
