using ProbablyOverhaul.Dialogue;
using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Unity;

// Authored shop fixtures supply either localized static text or a prompt derived from the live shop state.
public enum FixturePrompt { Caption, Bell, Dismiss, Shutter, Door, Bed, Calendar, Tablet, Transfer, Waiting, PC, Magnifier, Shotgun, Trash, Dossier, Tapes }

public class ShopFixtureHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public FixturePrompt Prompt { get; set; }
    public ResourceId? CustomControlId { get; set; }
    public Func<string> Caption;
    public Func<ShopSession, string> ReadText;
    public Action<ShopFixtureHint, bool> Hover;
    public string ControlKey => GetComponentInParent<ShopFixtureDrop>()?.ControlKey ?? ResolveControlId().FullId;

    public ResourceId ResolveControlId()
    {
        if (CustomControlId is { } custom) return custom;
        if (GetComponentInParent<ShopFixtureDrop>() is { Facility: { } facility }) return facility;
        return Prompt switch
        {
            FixturePrompt.Bell => ShopControls.Bell,
            FixturePrompt.Dismiss => ShopControls.Dismiss,
            FixturePrompt.Shutter => ShopControls.Shutter,
            FixturePrompt.Door => ShopControls.Door,
            FixturePrompt.Bed => ShopControls.Bed,
            FixturePrompt.Calendar => ShopControls.Calendar,
            FixturePrompt.Tablet => ShopControls.Tablet,
            FixturePrompt.Transfer => ShopControls.Transfer,
            FixturePrompt.Waiting => ShopControls.Waiting,
            FixturePrompt.PC => ShopControls.PC,
            FixturePrompt.Magnifier => ShopControls.Magnifier,
            FixturePrompt.Shotgun => ShopControls.Shotgun,
            FixturePrompt.Trash => ShopControls.Trash,
            FixturePrompt.Dossier => ShopControls.Dossier,
            FixturePrompt.Tapes => ShopControls.Tapes,
            _ => ShopControls.Control(ResourceId.VanillaSource, gameObject != null ? gameObject.name : "caption")
        };
    }

    public void OnPointerEnter(PointerEventData data) => Hover?.Invoke(this, true);
    public void OnPointerExit(PointerEventData data) => Hover?.Invoke(this, false);
    private void OnDisable() => Hover?.Invoke(this, false);

    public (string Table, string Value, int Count) Read(ShopSession shop)
    {
        if (ReadText != null) return (null, ReadText(shop), 0);
        string key = Prompt switch
        {
            FixturePrompt.Bell => !shop.Get<ShopStorefront>().IsShutterOpen ? "inte_bell_closed" : shop.CurrentVisit == null ? "inte_bell_next" :
                shop.Get<DialogueSession>().AllowsDismiss ? "inte_bell_dismiss" : "inte_bell_cant_dismiss",
            FixturePrompt.Dismiss => shop.CurrentVisit != null && !shop.Get<DialogueSession>().AllowsDismiss ? "inte_dimiss_cant" : "inte_dimiss_no_call",
            FixturePrompt.Shutter => shop.Get<ShopStorefront>().ClosedForDay ? "inte_shutter_ended" : !shop.Get<ShopStorefront>().IsShutterOpen ? "inte_shutter_start" :
                shop.Get<ShopStorefront>().CanCloseShutter ? "inte_shutter_dismiss" : "inte_shutter_cant",
            FixturePrompt.Bed => shop.Get<ShopStorefront>().ClosedForDay ? "inte_sleep_normal" : shop.Get<ShopStorefront>().IsShutterOpen ? "inte_sleep_cant_open" : "inte_sleep_cant",
            FixturePrompt.Calendar => "inte_calendar_hover",
            FixturePrompt.PC => "inte_pc",
            FixturePrompt.Tablet => "inte_tablet_hover",
            FixturePrompt.Transfer => "inte_transfer",
            _ => null
        };
        if (Prompt == FixturePrompt.Trash) return ("Item", "item_trashcan_name", 0);
        if (Prompt == FixturePrompt.Dossier) return ("Item", "item_dossier_name", 0);
        if (Prompt == FixturePrompt.Tapes) return ("Item", "item_cassette_player_name", 0);
        if (Prompt == FixturePrompt.Shotgun) return ("Mechanic",shop.Get<CounterSecuritySession>().CanDrawSidearm ? "shotgun_equip" : "shotgun_cant_equip",0);
        if (Prompt == FixturePrompt.Magnifier) return ("Interactable", "magnifying_screen", 0);
        if (Prompt == FixturePrompt.Door)
        {
            if (shop.Player.TryGet<Scavenging.IScavengingInjuries>(out var injuries) && injuries.Wound.Value.Severity > 5) return ("Interactable","door_wounded",0);
            if (shop.Get<ShopStorefront>().ClosedForDay && shop.Player.Get<Players.PlayerOuting>().LastOutingDay == shop.Day) return ("Interactable","door_too_late",0);
            int nights = shop.Get<ShopTravel>().OutingRestNightsLeft;
            if (nights > 0) return ("Interactable",nights == 1 ? "door_agoraphobia_rest_last" : "door_agoraphobia_rest",nights);
            if (shop.GetMarketEvents()?.TransitClosed == true) return ("Interactable","door_crackdown",0);
            return ("Interactable",shop.Get<ShopStorefront>().ClosedForDay ? "door_leave_store" : "door_day_not_over",0);
        }
        if (Prompt == FixturePrompt.Waiting)
            return ("UI", shop.Get<ShopStorefront>().IsShutterOpen ? "inte_client_counter" : null, shop.Get<ShopVisitQueue>().Count);
        return key != null ? ("UI", key, 0) : (null, Caption?.Invoke(), 0);
    }
}
