using ProbablyOverhaul.Presentation;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopConsoleView
{
    private readonly ShopConsoleCommands commands;
    private readonly RuntimeLoop loop;
    private readonly RectTransform parent;
    private readonly TMP_FontAsset font;
    private readonly Action afterCommand;
    private readonly Queue<string> history = new();
    private GameObject modal;
    private TMP_Text output;
    private TMP_Text tickRate;
    private TMP_InputField input;
    private ScrollRect scroll;
    private IGameItem pointer;
    internal bool Visible => modal != null && modal.activeSelf;

    internal ShopConsoleView(ShopSession shop, RuntimeLoop loop, RectTransform parent, TMP_FontAsset font, Action afterCommand)
    {
        commands = new ShopConsoleCommands(shop, loop);
        this.loop = loop;
        this.parent = parent;
        this.font = font;
        this.afterCommand = afterCommand;
    }

    internal void Log(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (history.Count == 50) history.Dequeue();
        history.Enqueue(text);
        if (Visible) RenderLog();
    }

    internal void Toggle(IGameItem hovered)
    {
        if (Visible)
        {
            loop.TickRateChanged -= DrawTickRate;
            modal.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            pointer = null;
            return;
        }
        pointer = hovered;
        if (modal == null) Build();
        modal.SetActive(true);
        modal.transform.SetAsLastSibling();
        loop.TickRateChanged += DrawTickRate;
        DrawTickRate();
        RenderLog();
        input.Select();
        input.ActivateInputField();
    }

    private void DrawTickRate() => tickRate.text = commands.TickStatus();
    internal void Unmount() => loop.TickRateChanged -= DrawTickRate;

    private TMP_Text Text(RectTransform parent, string name)
    {
        var label = WindowUI.Label(WindowUI.Stretch(parent, name), font, 11, TextAlignmentOptions.TopLeft);
        label.richText = false;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.raycastTarget = false;
        return label;
    }

    private void Build()
    {
        modal = WindowUI.Panel(parent, "Developer console");
        modal.GetComponent<Image>().color = new Color(0, 0, 0, .35f);
        var panel = WindowUI.Stretch(modal.transform, "Terminal");
        panel.anchorMin = new Vector2(.04f, .44f);
        panel.anchorMax = new Vector2(.96f, .97f);
        panel.gameObject.AddComponent<Image>().color = new Color(.07f, .08f, .1f, .98f);
        var viewport = WindowUI.Stretch(panel, "Log viewport");
        viewport.offsetMin = new Vector2(7, 24);
        viewport.offsetMax = new Vector2(-7, -23);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 20;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        output = Text(viewport, "Command output");
        var content = output.rectTransform;
        content.anchorMin = Vector2.up; content.anchorMax = Vector2.one;
        content.pivot = Vector2.up;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;

        var status = WindowUI.Stretch(panel, "Tick rate");
        status.anchorMin = Vector2.up;
        status.offsetMin = new Vector2(7, -21);
        status.offsetMax = new Vector2(-7, -3);
        tickRate = Text(status, "TPS");
        tickRate.alignment = TextAlignmentOptions.TopRight;

        var field = WindowUI.Stretch(panel, "Command");
        field.anchorMax = Vector2.right;
        field.offsetMin = new Vector2(5, 4); field.offsetMax = new Vector2(-5, 22);
        var background = field.gameObject.AddComponent<Image>();
        background.color = new Color(.15f, .17f, .20f);
        var textArea = WindowUI.Stretch(field, "Command viewport");
        textArea.offsetMin = new Vector2(4, 0); textArea.offsetMax = new Vector2(-4, 0);
        textArea.gameObject.AddComponent<RectMask2D>();
        var text = Text(textArea, "Input");
        text.alignment = TextAlignmentOptions.MidlineLeft;
        input = field.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = background;
        input.textViewport = textArea;
        input.textComponent = text;
        input.fontAsset = font;
        input.pointSize = 11;
        input.richText = false;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.onSubmit.AddListener(Submit);
        history.Enqueue("/help");
    }

    private void Submit(string line)
    {
        if (!Visible || input.wasCanceled || string.IsNullOrWhiteSpace(line)) return;
        Log("> " + line);
        try { Log(commands.Execute(line, pointer)); afterCommand(); }
        catch (Exception error) { Log(error.Message); }
        input.SetTextWithoutNotify("");
        input.ActivateInputField();
    }

    private void RenderLog()
    {
        output.text = string.Join("\n", history);
        LayoutRebuilder.ForceRebuildLayoutImmediate(output.rectTransform);
        scroll.verticalNormalizedPosition = 0;
    }
}
