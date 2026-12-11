using ProbablyOverhaul.NewGame;
using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Routes the active visit to its counter view and controls the customer's hit area.</summary>
internal sealed class ShopCounterConversation
{
    private sealed class CustomerHoverProbe : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal ShopCounterConversation Owner;
        public void OnPointerEnter(PointerEventData eventData) { if (Owner != null) Owner.CustomerHovered = true; }
        public void OnPointerExit(PointerEventData eventData) { if (Owner != null) Owner.CustomerHovered = false; }
        private void OnDisable() { if (Owner != null) Owner.CustomerHovered = false; }
    }

    internal bool CustomerHovered { get; private set; }
    private readonly ShopSession shop;
    private readonly ShopViewResources visuals;
    private readonly Image portrait;
    private readonly CounterDialogueContext context;
    private readonly RectTransform normalRoot;
    private int normalIndex;
    private ICounterDialogueView view;
    private ShopSpriteReference shownArt;
    private DialogueText shownName;
    private int nameRevision;
    private string caption;
    private readonly Audio.AudioSystem audio;
    private DialogueLine[] aimLines;
    private int aimLine;
    private float advanceAt;

    internal ShopCounterConversation(RectTransform canvas, ShopViewResources visuals, ShopSession shop, ShopSpriteHighlight highlight,
        Action advance, Action<int> choose, Action trade, Audio.AudioSystem audio)
    {
        this.shop = shop; this.visuals = visuals; this.audio = audio;
        shop.Get<DialogueSession>().LineEntered += OfficerLine;
        shop.Get<CounterSecuritySession>().ReportEscortRequested += HandleReportEscort;
        normalRoot = canvas;
        var dialogueRoot = WindowUI.Stretch(canvas, "Counter dialogue");
        context = new CounterDialogueContext(dialogueRoot, () =>
        {
            if (shop.Get<CounterSecuritySession>().IsAiming) AdvanceAim();
            else if (visuals.Arrest?.WaitingForOfficer != true) advance();
        }, choose, trade, visuals.Translate);
        portrait = WindowUI.Image(canvas, "Customer at counter");
        portrait.rectTransform.SetAsFirstSibling();
        portrait.rectTransform.anchorMin = portrait.rectTransform.anchorMax = new Vector2(.5f, .5f);
        portrait.rectTransform.pivot = new Vector2(.5f, 0);
        portrait.rectTransform.anchoredPosition = new Vector2(0, 14);
        portrait.rectTransform.sizeDelta = new Vector2(288, 211);
        portrait.preserveAspect = true;
        // Limit the clickable region to the person, keeping empty space beside them available to the shop.
        portrait.raycastPadding = new Vector4(64, 0, 64, 40);
        var talk = WindowUI.Button(portrait, Interact);
        talk.gameObject.AddComponent<CustomerHoverProbe>().Owner = this;
        if (visuals.Actor == null) ShopHoverOutline.Bind(talk, highlight);
        else portrait.color = Color.clear;
        portrait.gameObject.SetActive(false);

        view = new ShopDialogueHud(visuals.Dialogue, context, visuals, audio);
    }
    private void OfficerLine(DialogueLine line)
    {
        if (shop.CurrentVisit?.Data["arrest.line"] != null) visuals.Arrest?.Reported();
    }
    internal void Replace(Func<CounterDialogueContext, ICounterDialogueView> build)
    {
        var replacement = build(context) ?? throw new InvalidOperationException("A counter dialogue builder returned no view.");
        view.Dispose(); view = replacement;
    }
    private void Interact()
    {
        if (shop.Get<ShopCounterTrade>().CanDiscussTrade) context.Trade();
        else view.AdvanceFromBubble();
    }
    internal void CloseupLayer(RectTransform overlay, bool armed)
    {
        if (overlay != null)
        {
            context.BeginProjection(visuals.CounterCamera, visuals.CloseupCamera, visuals.Canvas, visuals.OverlayCanvas ?? visuals.Canvas);
            normalIndex = context.Root.GetSiblingIndex();
            context.Root.SetParent(overlay, false);
            context.Root.SetAsLastSibling();
            if (!armed) return;
            aimLines = shop.CurrentVisit?.TryGet<CounterAimReaction>(out var response) == true ? response.Open(shop) : null;
            aimLine = -1;
            AdvanceAim();
        }
        else
        {
            if (armed) EndAimReaction();
            context.EndProjection();
            context.Root.SetParent(normalRoot, false);
            context.Root.SetSiblingIndex(normalIndex);
            if (armed) view.Invalidate();
        }
    }
    internal void ProjectSceneAnchors() => context.Project();
    private void AdvanceAim()
    {
        if (aimLines == null || ++aimLine >= aimLines.Length) { EndAimReaction(); return; }
        view.Show(aimLines[aimLine],caption,true,false,true);
        advanceAt = float.PositiveInfinity;
    }

    internal void EndAimReaction()
    {
        aimLines = null;
        view.Show(null,caption,false,false,false);
    }

    internal void UpdateAimReaction()
    {
        if (aimLines == null) return;
        view.Show(aimLines[aimLine],caption,true,false,true);
        if (aimLines == null || view.Revealing) return;
        if (float.IsPositiveInfinity(advanceAt)) advanceAt = Time.time + visuals.Dialogue.LineDelay();
        if (Time.time >= advanceAt && (aimLine+1 == aimLines.Length || visuals.Dialogue.AutoAdvance())) AdvanceAim();
    }
    internal void Invalidate() => view.Invalidate();
    private void HandleReportEscort(ShopVisit visit)
    {
        visuals.Actor?.Show(null, null, leaveByEntrance: true);
        if (visuals.Arrest != null) visuals.Arrest.Escort(visit);
        else shop.Get<CounterSecuritySession>().FinishReportEscort(visit);
    }
    internal void Unmount()
    {
        shop.Get<DialogueSession>().LineEntered -= OfficerLine;
        shop.Get<CounterSecuritySession>().ReportEscortRequested -= HandleReportEscort;
        visuals.Arrest?.Dispose();
        view.Dispose();
    }
    internal void Draw(bool servicesOpen)
    {
        var visit = shop.Get<ShopStorefront>().IsShutterOpen && !shop.Get<ShopTravel>().IsOutside && shop.Get<RunOutcome>().Ending == null ? shop.CurrentVisit : null;
        if (visuals.Arrest != null)
        {
            visuals.Arrest.Update(shop,visit,visuals,audio);
            if (visit != shop.CurrentVisit) visit = null;
        }
        bool escaped = visuals.Arrest?.Escaped ?? ((int?)visit?.Data["arrest.outcome"] == (int)SecurityOutcome.Aug && (bool?)visit.Data["arrest.shot"] != true);
        ShopSpriteReference art = null;
        bool fallen = (bool?)visit?.Data["arrest.shot"] == true && (int?)visit.Data["arrest.outcome"] != (int)SecurityOutcome.SurvivedShot;
        visuals.ShotView?.ShowBody(fallen);
        if (!fallen && !escaped && visit != null && visit.TryGet<ICustomerPortrait>(out var look)) art = look.Art;
        if (!ReferenceEquals(art, shownArt))
        {
            view.Invalidate();
            shownArt = art;
            portrait.sprite = visuals.Art(art);
            portrait.gameObject.SetActive(portrait.sprite != null);
        }
        bool escorting = visuals.Arrest?.Escorting ?? false;
        bool escortDeparture = visuals.Arrest?.EscortDeparture ?? false;
        if (fallen) visuals.Actor?.HideImmediately();
        else if (escaped || escortDeparture) visuals.Actor?.Show(null, null, leaveByEntrance: true);
        else visuals.Actor?.Show(visit, portrait.sprite);
        bool visible = !escorting && visit != null && !servicesOpen && (escaped ? (string)visit.Data["arrest.line"] != "alarm" &&
            visuals.Arrest?.WaitingForOfficer != true : visuals.Actor == null || portrait.sprite == null || visuals.Actor.AtCounter);
        if (escaped && visuals.Arrest == null && (string)visit.Data["arrest.line"] == "alarm") shop.Get<DialogueSession>().Advance();
        var line = visible && (!fallen || visuals.Arrest?.WaitingForOfficer != true) ? shop.Get<DialogueSession>().Current : null;
        bool canTrade = visible && shop.Get<ShopCounterTrade>().CanDiscussTrade;
        bool interactive = line != null || canTrade || visible && shop.Get<CounterSecuritySession>().IsAiming;
        if (portrait.raycastTarget != interactive) portrait.raycastTarget = interactive;
        var name = shop.CurrentCustomerName;
        if (shownName != name || nameRevision != shop.Texts.Revision)
        {
            shownName = name;
            nameRevision = shop.Texts.Revision;
            caption = name?.ResolveIn(shop.Texts, shop.Text);
        }
        view.Show(shop.Get<CounterSecuritySession>().IsAiming ? null : line, caption, visible && !shop.Get<CounterSecuritySession>().IsAiming, canTrade, portrait.sprite == null);
    }
}
