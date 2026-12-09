using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaPhoneLayout
{
    internal static PhoneLayout Read(PhoneUIManager art, DialoguePhoneUIManager bubbles)
    {
        var layout = new PhoneLayout {
            Panel = art.phonePanel, Book = art.phoneBookUIManager?.gameObject, Number = art.numberDisplay, Status = art.statusDisplay,
            Caller = (bubbles.clientBubble.gameObject, bubbles.clientBubble.textfield),
            Player = (bubbles.playerBubble.gameObject, bubbles.playerBubble.textfield), Name = bubbles.clientNameTMP, NamePlate = bubbles.clientNameBubble,
            AutoAdvance = () => EmporiumOption.Instance != null && EmporiumOption.Instance.autoNextDialog,
            LineDelay = () => DialogUIManager.ScaleByDialogSpeed(1f) + DialogUIManager.GetTypewriterDelay()
        };
        if (art.phoneBookUIManager is {} book && book.contactElementPrefab.TryGetComponent<ContactElement>(out var contact))
        {
            var parent = (RectTransform)book.layoutGroup.transform;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i).gameObject;
                if (child.activeSelf) layout.AuthoredContacts.Add(child);
            }
            var bounds = new TradeTabletArtwork.Bounds((RectTransform)contact.transform);
            var name = VanillaTradeLayout.Caption(contact.titleTMP);
            var status = VanillaTradeLayout.Caption(contact.statusTMP);
            var dial = new TradeTabletArtwork.Control(contact.GetComponentInChildren<Button>(true));
            layout.CreateContact = () =>
            {
                var row = bounds.Create(parent, "Contact");
                var size = row.gameObject.AddComponent<LayoutElement>(); size.preferredHeight = row.sizeDelta.y;
                var button = dial.Build(row, "Dial");
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var control = (RectTransform)button.transform;
                return (row, button, name.Build(control, "Name"), status.Build(control, "Status"));
            };
        }
        VanillaDialogueLayout.TakeTextOwnership(layout.Caller.Label);
        VanillaDialogueLayout.TakeTextOwnership(layout.Player.Label);
        if (art.phonePanel.TryGetComponent<UIDragHandler>(out var drag)) layout.DragClampIgnored = drag.ignoreClamp;
        foreach (var key in art.phonePanel.GetComponentsInChildren<PhoneButton>(true))
            layout.Keys.Add((key.GetComponent<Button>(), key.number));
        foreach (var b in art.phonePanel.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == "CloseUI") { layout.Close.Add(b); break; }
        foreach (var choice in bubbles.dialogChoiceBubbles) layout.Choices.Add((choice.gameObject, choice.TMP));
        if (bubbles.dialogChoiceBubbles.Count > 0)
        {
            var template = bubbles.dialogChoiceBubbles[0];
            var parent = template.transform.parent;
            layout.AddChoice = () => {
                var copy = Object.Instantiate(template, parent, false);
                copy.enabled = false;
                return (copy.gameObject, copy.TMP);
            };
        }
        return layout;
    }
}
