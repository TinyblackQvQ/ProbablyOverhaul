using System.Linq;
using UnityEngine.Localization.Settings;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaDialogueLayout
{
    // Febucci uses DontRender because it submits the mesh itself. Restore normal TMP rendering when taking ownership.
    internal static void TakeTextOwnership(TMPro.TMP_Text label)
    {
        foreach (var writer in label.GetComponents<Febucci.UI.TypewriterByCharacter>()) writer.enabled = false;
        foreach (var animator in label.GetComponents<Febucci.UI.Core.TAnimCore>()) animator.enabled = false;
        if (label.TryGetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>(out var binding)) binding.enabled = false;
        label.renderMode = TMPro.TextRenderFlags.Render;
        label.firstVisibleCharacter = 0;
        label.maxVisibleCharacters = int.MaxValue;
    }

    internal static CounterDialogueLayout Read(DialogUIManager art)
    {
        DialogueBubbleView Bubble(TextBubble view)
        {
            var writer = view.typewriter;
            System.Func<TypewriterTiming> timingForLine = null;
            if (writer != null)
            {
                if (writer.waitForNormalChars > 0)
                {
                    var timing = new TypewriterTiming(writer.waitForNormalChars, writer.waitMiddle, writer.waitLong,
                        writer.avoidMultiplePunctuactionWait, writer.waitForNewLines, writer.waitForLastCharacter);
                    bool tracksSpeed = ReferenceEquals(view, art.clientBubble) || ReferenceEquals(view, art.playerBubble);
                    timingForLine = () =>
                    {
                        var locale = LocalizationSettings.SelectedLocale?.Identifier.Code;
                        float factor = locale is "zh" or "zh-Hans" or "ja" or "ko" ? .35f : 1;
                        float speed = EmporiumOption.Instance == null ? 1 : EmporiumOption.Instance.dialogSpeed * 2 + .2f;
                        return tracksSpeed ? timing.AtSpeed(speed * factor) : timing;
                    };
                }
                writer.enabled = false;
            }
            TakeTextOwnership(view.textfield);
            return new DialogueBubbleView { gameObject = view.gameObject, Text = view.textfield, Timing = timingForLine };
        }
        DialogueChoiceView Choice(DialogChoiceBubble view)
        {
            view.enabled = false;
            return new DialogueChoiceView { gameObject = view.gameObject, Button = view.GetComponent<Button>(), TMP = view.TMP };
        }
        var layout = new CounterDialogueLayout {
            clientBubble = Bubble(art.clientBubble), playerBubble = Bubble(art.playerBubble), secBubble = Bubble(art.secBubble),
            clientNameBubble = art.clientNameBubble, secNameBubble = art.secNameBubble, clientNameTMP = art.clientNameTMP,
            dialogChoiceBubbles = art.dialogChoiceBubbles.Select(Choice).ToList(), AdvancePressed = () => KeyBindHelper.GetKeyDown("advance_dialogue"),
            Scale = () => EmporiumOption.DialogBubbleScale,
            AutoAdvance = () => EmporiumOption.Instance != null && EmporiumOption.Instance.autoNextDialog,
            LineDelay = () => DialogUIManager.ScaleByDialogSpeed(1f) + DialogUIManager.GetTypewriterDelay()
        };
        if (art.dialogChoiceBubbles.Count > 0)
        {
            var template = art.dialogChoiceBubbles[art.dialogChoiceBubbles.Count - 1];
            var parent = template.transform.parent;
            layout.AddChoice = () => Choice(Object.Instantiate(template, parent, false));
        }
        return layout;
    }
}
