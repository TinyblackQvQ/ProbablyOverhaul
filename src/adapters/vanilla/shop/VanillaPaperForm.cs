using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaPaperForm
{
    internal static PaperFormControls Read(CustomUIManager menus)
    {
        var frame = menus.windowPrefab.GetComponent<CustomUIWindowFrame>();
        var label = menus.labelPrefab.GetComponentInChildren<TMP_Text>(true);
        var toggle = menus.togglePrefab.GetComponentInChildren<Toggle>(true);
        var scroll = menus.scrollViewPrefab.GetComponentInChildren<ScrollRect>(true);
        var button = menus.buttonPrefab.GetComponentInChildren<Button>(true);
        var input = menus.inputFieldPrefab.GetComponentInChildren<TMP_InputField>(true);
        var remove = menus.closeButtonPrefab.GetComponentInChildren<Button>(true);
        var bar = scroll.verticalScrollbar;
        return new PaperFormControls
        {
            Accepted = RenderHandler.GetColorFromPalette(RenderHandler.ColorPalette.LightGreen),
            Rejected = RenderHandler.GetColorFromPalette(RenderHandler.ColorPalette.LightRed),
            Frame = VanillaPanelArtwork.ReadForm((RectTransform)frame.transform, ("title",frame.titleText), ("drag",frame.dragHandle),
                ("content",frame.contentRoot), ("close",frame.closeButton)),
            Label = VanillaPanelArtwork.ReadForm((RectTransform)menus.labelPrefab.transform, ("text",label)),
            Toggle = VanillaPanelArtwork.ReadForm((RectTransform)menus.togglePrefab.transform, ("face",toggle.targetGraphic),
                ("mark",toggle.graphic),("text",toggle.GetComponentInChildren<TMP_Text>(true))),
            Scroll = VanillaPanelArtwork.ReadForm((RectTransform)menus.scrollViewPrefab.transform, ("scroll",scroll), ("viewport",scroll.viewport),
                ("content",scroll.content),("bar",bar),("handle",bar.handleRect)),
            Button = VanillaPanelArtwork.ReadForm((RectTransform)menus.buttonPrefab.transform, ("button",button),("text",button.GetComponentInChildren<TMP_Text>(true))),
            Input = VanillaPanelArtwork.ReadForm((RectTransform)menus.inputFieldPrefab.transform, ("field",input), ("viewport",input.textViewport),
                ("text",input.textComponent), ("placeholder",input.placeholder), ("face",input.targetGraphic)),
            Remove = VanillaPanelArtwork.ReadForm((RectTransform)menus.closeButtonPrefab.transform, ("button",remove), ("face",remove.targetGraphic)),
            StyleInput = Style(input), StyleRemove = Style(remove), StyleClose = Style(frame.closeButton), StyleButton = Style(button), StyleToggle = Style(toggle), StyleBar = Style(bar),
            StyleEditor = field =>
            {
                field.contentType = input.contentType;
                field.lineType = input.lineType;
                field.characterLimit = input.characterLimit;
                field.onFocusSelectAll = input.onFocusSelectAll;
                field.restoreOriginalTextOnEscape = input.restoreOriginalTextOnEscape;
                field.customCaretColor = input.customCaretColor;
                field.caretColor = input.caretColor;
                field.caretBlinkRate = input.caretBlinkRate;
                field.caretWidth = input.caretWidth;
                field.selectionColor = input.selectionColor;
                field.richText = input.richText;
            },
            ScrollVisibility = scroll.verticalScrollbarVisibility, ScrollbarSpacing = scroll.verticalScrollbarSpacing,
            PreferredButtonWidth = button.GetComponent<LayoutElement>()?.preferredWidth ?? -1,
            Elasticity = scroll.elasticity, ToggleTransition = toggle.toggleTransition
        };
    }

    private static System.Action<Selectable> Style(Selectable template) => control =>
    {
        control.transition = template.transition; control.colors = template.colors; control.spriteState = template.spriteState;
        control.navigation = template.navigation;
    };
}
