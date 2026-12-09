using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class DialogueBubbleView
{
    public GameObject gameObject;
    public TMP_Text Text;
    public Func<TypewriterTiming> Timing;
    private LayoutElement width;
    private float authoredWidth;

    internal void Fit(string text)
    {
        if (width == null)
        {
            width = Text.GetComponent<LayoutElement>() ?? Text.gameObject.AddComponent<LayoutElement>();
            authoredWidth = width.preferredWidth > 0 ? width.preferredWidth : Mathf.Max(1, gameObject.GetComponentInParent<Canvas>().GetComponent<RectTransform>().rect.width * .4f);
        }
        Text.text = text;
        Text.verticalAlignment = VerticalAlignmentOptions.Top;
        Text.useMaxVisibleDescender = false;
        width.minWidth = 0;
        width.preferredWidth = Mathf.Min(authoredWidth, Mathf.Ceil(Text.GetPreferredValues(text).x) + 1);
        width.preferredHeight = Mathf.Ceil(Text.GetPreferredValues(text, width.preferredWidth, Mathf.Infinity).y);
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)gameObject.transform);
    }
}
public class DialogueChoiceView
{
    public GameObject gameObject;
    public TMP_Text TMP;
    public Button Button;
    internal void SetInteractable(bool enabled)
    {
        var group = gameObject.GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
        group.alpha = enabled ? 1 : .9f; group.interactable = enabled; group.blocksRaycasts = true;
        var colors = Button.colors; colors.disabledColor = colors.normalColor; Button.colors = colors;
        Button.interactable = enabled;
    }
}
public class CounterDialogueLayout
{
    public DialogueBubbleView clientBubble, playerBubble, secBubble;
    public GameObject clientNameBubble, secNameBubble;
    public TMP_Text clientNameTMP;
    public List<DialogueChoiceView> dialogChoiceBubbles;
    public Func<DialogueChoiceView> AddChoice;
    public Func<bool> AdvancePressed;
    public Func<bool> AutoAdvance;
    public Func<float> LineDelay;
    public Func<float> Scale;
}
public class ShopDialogueHud : ICounterDialogueView
{
    private readonly CounterDialogueLayout layout;
    private readonly ShopViewResources visuals;
    private readonly Audio.AudioSystem audio;
    private Audio.AudioPlayback characterVoice;
    private readonly int[] nextClip = new int[3];
    private readonly float[] lastSound = { -1, -1, -1 };
    private void Voice()
    {
        int speaker = (int)showing.Position;
        if (Time.time - lastSound[speaker] <= .07f) return;
        var cue = visuals.CharacterCues[nextClip[speaker]];
        if (cue == null || audio == null) return;
        characterVoice?.Stop();
        characterVoice = audio.Channel<Audio.EffectsChannel>().Play(cue);
        nextClip[speaker] = (nextClip[speaker] + 1) % 3;
        lastSound[speaker] = Time.time;
    }
    private bool invalidated;
    private readonly List<(RectTransform Rect, Vector3 Scale, Vector2 Position, RectTransform Leader, Vector2 LeaderStart)> geometry = new();
    private readonly List<WindowPanel> panels = new();
    private readonly RectTransform layer;
    private readonly CounterDialogueContext context;
    private readonly List<(RectTransform Group, SceneUIAnchor Anchor)> speakers = new();
    private void Register(GameObject part, GameObject leader = null, RectTransform parent = null)
    {
        var panel = new WindowPanel(part); panel.Mount(parent ?? layer, null); panels.Add(panel);
        var rect = (RectTransform)part.transform; var anchor = leader == null ? null : (RectTransform)leader.transform;
        geometry.Add((rect, rect.localScale, rect.anchoredPosition, anchor, anchor == null ? Vector2.zero : anchor.anchoredPosition));
    }
    private void RegisterSpeaker(GameObject bubble, GameObject name)
    {
        var group = WindowUI.Stretch(layer, bubble.name + " anchor");
        Register(bubble, parent: group);
        Register(name, bubble, group);
        speakers.Add((group, context.TrackSceneAnchor(group, (RectTransform)bubble.transform)));
    }
    private void Scale()
    {
        float factor = layout.Scale();
        foreach (var entry in geometry)
        {
            entry.Rect.localScale = entry.Scale * factor;
            if (entry.Leader != null) entry.Rect.anchoredPosition = entry.Leader.anchoredPosition + (entry.Position - entry.LeaderStart) * factor;
        }
    }
    private readonly List<DialogueChoiceView> choices;
    private readonly List<Button> choiceButtons = new();
    private DialogueLine showing;
    private DialogueBubbleView bubble;
    private TextPlayback playback;
    public bool Revealing => playback != null && playback.IsPlaying;
    private Action advance;
    private Action<int> choose;
    private int shownChoices;
    private float autoAdvanceAt = float.PositiveInfinity;

    internal ShopDialogueHud(CounterDialogueLayout layout, CounterDialogueContext context, ShopViewResources visuals, Audio.AudioSystem audio)
    {
        this.visuals = visuals; this.audio = audio;
        this.layout = layout; this.context = context; layer = context.Root;
        advance = context.Next; choose = context.Choose;
        choices = new List<DialogueChoiceView>(layout.dialogChoiceBubbles);
        RegisterSpeaker(layout.clientBubble.gameObject, layout.clientNameBubble);
        RegisterSpeaker(layout.secBubble.gameObject, layout.secNameBubble);
        Register(layout.playerBubble.gameObject);
        foreach (var part in new[] { layout.clientBubble.gameObject, layout.playerBubble.gameObject, layout.secBubble.gameObject,
            layout.clientNameBubble, layout.secNameBubble })
        {
            WindowUI.ReceivePointer((RectTransform)part.transform);
            var button = part.GetComponent<Button>() ?? part.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            WindowControls.Bind(button, AdvanceFromBubble);
        }
        for (int i = 0; i < choices.Count; i++) BindChoice(i);
        Hide();
    }
    private void BindChoice(int i)
    {
        var choice = choices[i];
        Register(choice.gameObject, i == 0 ? null : choices[0].gameObject);
        var button = choice.Button;
        choiceButtons.Add(button);
        WindowControls.Bind(button, () => { if (showing != null && i < showing.Choices.Count && showing.Choices[i].Available) choose(i); });
    }
    private void Hide()
    {
        layout.clientBubble.gameObject.SetActive(false);
        layout.playerBubble.gameObject.SetActive(false);
        layout.secBubble.gameObject.SetActive(false);
        layout.clientNameBubble.SetActive(false);
        layout.secNameBubble.SetActive(false);
        foreach (var choice in choices) choice.gameObject.SetActive(false);
        playback?.Release(); playback = null;
        bubble = null; showing = null; shownChoices = 0;
        autoAdvanceAt = float.PositiveInfinity;
    }
    public void Invalidate() => invalidated = true;
    public void AdvanceFromBubble()
    {
        if (bubble == null) return;
        if (playback != null && playback.IsPlaying) playback.Finish();
        else if (showing.Choices.Count == 0) advance();
    }
    public void Show(DialogueLine line, string customerName, bool visible, bool canTrade, bool showName)
    {
        if (!invalidated && ReferenceEquals(showing, line)) { UpdateChoices(); return; }
        invalidated = false;
        var translate = visuals.Translate;
        bool typewriter = visuals.Typewriter;
        Hide();
        if (line == null) return;
        showing = line;
        bubble = line.Position switch { DialogueSpeakerPosition.Player => layout.playerBubble, DialogueSpeakerPosition.Security => layout.secBubble, _ => layout.clientBubble };
        bubble.gameObject.SetActive(true);
        if (line.Position == DialogueSpeakerPosition.Customer)
        {
            layout.clientNameBubble.SetActive(true);
            layout.clientNameTMP.text = line.Speaker?.Resolve(translate) ?? customerName;
        }
        else if (line.Position == DialogueSpeakerPosition.Security) layout.secNameBubble.SetActive(true);
        Scale();
        var effect = visuals.RevealText == TextEffect.Typewriter && bubble.Timing != null ? TextEffect.Reveal(bubble.Timing(), 2f, .5f, Voice) : visuals.RevealText;
        string text = line.Text.Resolve(translate);
        bubble.Fit(text);
        playback = WindowUI.Text(bubble.Text, text, typewriter ? effect : null);
        for (int i = choices.Count; i < line.Choices.Count && choices.Count > 0 && layout.AddChoice != null; i++)
        {
            var last = choices[i-1];
            var copy = layout.AddChoice();
            var rect = (RectTransform)copy.gameObject.transform;
            var step = i > 1 ? ((RectTransform)last.gameObject.transform).anchoredPosition - ((RectTransform)choices[i-2].gameObject.transform).anchoredPosition : Vector2.down * rect.rect.height;
            rect.anchoredPosition += step;
            choices.Add(copy);
            BindChoice(i);
        }
        shownChoices = Math.Min(line.Choices.Count, choices.Count);
        for (int i = 0; i < shownChoices; i++)
        {
            choices[i].gameObject.SetActive(true);
            choices[i].TMP.text = line.Choices[i].Label.Resolve(translate);
            choices[i].SetInteractable(line.Choices[i].Available);
        }
    }
    public void UpdateChoices()
    {
        if (showing != null && layout.AdvancePressed != null && layout.AdvancePressed())
        {
            AdvanceFromBubble();
            if (showing == null) return;
        }
        if (showing != null && shownChoices == 0 && showing.Choices.Count == 0 && !Revealing &&
            layout.AutoAdvance != null && layout.AutoAdvance())
        {
            if (float.IsPositiveInfinity(autoAdvanceAt))
                autoAdvanceAt = Time.time + Math.Max(0f, layout.LineDelay != null ? layout.LineDelay() : 1f);
            else if (Time.time >= autoAdvanceAt)
            {
                autoAdvanceAt = float.PositiveInfinity;
                advance();
                return;
            }
        }
        else autoAdvanceAt = float.PositiveInfinity;
        for (int i = 0; i < shownChoices; i++)
        {
            bool available = showing.Choices[i].Available;
            if (choiceButtons[i].interactable != available) choices[i].SetInteractable(available);
        }
    }
    public void Dispose()
    {
        Hide();
        for (int i = panels.Count - 1; i >= 0; i--) panels[i].Unmount();
        foreach (var speaker in speakers)
        {
            context.RemoveSceneAnchor(speaker.Anchor);
            UnityEngine.Object.Destroy(speaker.Group.gameObject);
        }
        for (int i = layout.dialogChoiceBubbles.Count; i < choices.Count; i++) UnityEngine.Object.Destroy(choices[i].gameObject);
        foreach (var button in choiceButtons) if (button != null) button.onClick.RemoveAllListeners();
        foreach (var part in new[] { layout.clientBubble.gameObject, layout.playerBubble.gameObject, layout.secBubble.gameObject, layout.clientNameBubble, layout.secNameBubble })
            part.GetComponent<Button>().onClick.RemoveAllListeners();
        panels.Clear(); geometry.Clear();
    }
}
