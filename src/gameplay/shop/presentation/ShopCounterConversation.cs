using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Routes the active visit to its counter view and controls the customer's hit area.</summary>
internal sealed class ShopCounterConversation
{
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
    private readonly Action shoot;
    private readonly Audio.AudioSystem audio;

    internal ShopCounterConversation(RectTransform canvas, ShopViewResources visuals, ShopSession shop, ShopSpriteHighlight highlight,
        Action advance, Action<int> choose, Action trade, Action shoot, Audio.AudioSystem audio)
    {
        this.shop = shop; this.visuals = visuals; this.shoot = shoot; this.audio = audio;
        shop.Conversation.LineEntered += OfficerLine;
        if (visuals.Arrest != null) shop.Get<CounterSecuritySession>().ReportEscortRequested += visuals.Arrest.Escort;
        normalRoot = canvas;
        var dialogueRoot = WindowUI.Stretch(canvas, "Counter dialogue");
        context = new CounterDialogueContext(dialogueRoot, () => { if (!shop.Get<CounterSecuritySession>().IsAiming && visuals.Arrest?.WaitingForOfficer != true) advance(); }, choose, trade, visuals.Translate);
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
        if (shop.Get<CounterSecuritySession>().IsAiming) shoot();
        else if (shop.CanDiscussTrade) context.Trade();
        else view.AdvanceFromBubble();
    }
    internal void EquippedLayer(RectTransform overlay)
    {
        if (overlay != null)
        {
            normalIndex = context.Root.GetSiblingIndex();
            context.Root.SetParent(overlay, false);
            var reaction = shop.CurrentVisit?.TryGet<CounterAimReaction>(out var response) == true ? response.Line : null;
            view.Show(reaction, caption, reaction != null, false, false);
        }
        else
        {
            context.Root.SetParent(normalRoot, false);
            context.Root.SetSiblingIndex(normalIndex);
            view.Invalidate();
        }
    }
    internal void Invalidate() => view.Invalidate();
    internal void Unmount()
    {
        shop.Conversation.LineEntered -= OfficerLine;
        if (visuals.Arrest != null) shop.Get<CounterSecuritySession>().ReportEscortRequested -= visuals.Arrest.Escort;
        visuals.Arrest?.Dispose();
        view.Dispose();
    }
    internal void Draw(bool servicesOpen)
    {
        var visit = shop.IsShutterOpen && !shop.IsOutside && shop.Ending == null ? shop.CurrentVisit : null;
        if (visuals.Arrest != null)
        {
            visuals.Arrest.Update(shop,visit,visuals,audio);
            if (visit != shop.CurrentVisit) visit = null;
        }
        bool escaped = visuals.Arrest?.Escaped ?? ((int?)visit?.Data["arrest.outcome"] == (int)SecurityOutcome.Aug && (bool?)visit.Data["arrest.shot"] != true);
        ShopSpriteReference art = null;
        if (!escaped && visit != null && visit.TryGet<ICustomerPortrait>(out var look)) art = look.Art;
        if (!ReferenceEquals(art, shownArt))
        {
            view.Invalidate();
            shownArt = art;
            portrait.sprite = visuals.Art(art);
            portrait.gameObject.SetActive(portrait.sprite != null);
        }
        bool escorting = visuals.Arrest?.Escorting ?? false;
        if (visuals.Actor != null) visuals.Actor.Show(escaped || escorting ? null : visit, portrait.sprite);
        bool visible = !escorting && visit != null && !servicesOpen && (escaped ? (string)visit.Data["arrest.line"] != "alarm" &&
            visuals.Arrest?.WaitingForOfficer != true : visuals.Actor == null || portrait.sprite == null || visuals.Actor.AtCounter);
        if (escaped && visuals.Arrest == null && (string)visit.Data["arrest.line"] == "alarm") shop.Conversation.Advance();
        var line = visible ? shop.Conversation.Current : null;
        bool canTrade = visible && shop.CanDiscussTrade;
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
