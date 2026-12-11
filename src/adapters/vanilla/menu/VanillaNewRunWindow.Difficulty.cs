using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed partial class VanillaNewRunWindow
{
    private void ShowDifficulties()
    {
        var frame = Page<NewGameDifficultyFrame>(CustomUIManager.Instance.newGameDifficultyPrefab, Step.Difficulty,
            "new_difficulty", "new_start_game", () => { Scene.StartRun(setup.CreateRequest()); Host.Close(this); });
        var choices = Scene.Content.NewGame.Difficulties;
        var borders = new List<(DifficultyDefinition Option, Image Border)>(3);
        void RefreshBorders()
        {
            foreach (var plate in borders)
                plate.Border.color = plate.Option == setup.Difficulty ? NewGameStyle.DIFF_PLATE_BORDER_SELECTED : NewGameStyle.DIFF_PLATE_BORDER_COLOR;
        }
        void Plates(int page)
        {
            difficultyPage = page;
            borders.Clear();
            Clear(frame.platesHost);
            for (int i = page * 3; i < Math.Min(page * 3 + 3, choices.Count); i++)
            {
                var choice = choices[i];
                var native = choice.Id.Source == ResourceId.VanillaSource ? Difficulty.Get(choice.Id.Id) : null;
                var border = NewGameUIElements.NewImage(frame.platesHost, choice.Id.FullId, (i - page * 3) * 306, 0, 288, 643,
                    frame.frame2Square, NewGameStyle.DIFF_PLATE_BORDER_COLOR, true);
                borders.Add((choice, border));
                Sprite art = choice.Icon is ResourceId icon ? Scene.Content.Assets.GetSprite(icon) :
                    string.IsNullOrEmpty(native?.iconKey) ? null : CustomUIManager.Instance.GetSprite(native.iconKey);
                if (art != null)
                    NewGameUIElements.NewImage(border.transform, "Image", 60, 10, 164, 164, art, Color.white).preserveAspect = true;
                var title = Text(frame, border.transform, "Title", 16, art != null ? 201 : 16, 256, 38,
                    choice.Title?.Value ?? native?.GetTitle() ?? choice.Id.Id, 28, NewGameStyle.DIFF_TITLE, TextAlignmentOptions.Center);
                title.fontStyle = FontStyles.UpperCase;
                Text(frame, border.transform, "Subtitle", 16, art != null ? 237 : 52, 256, 22,
                    choice.Description?.Value ?? native?.GetSubtitle() ?? "", 16, NewGameStyle.DIFF_SUBTITLE,
                    TextAlignmentOptions.Center, font: FontLoader.FontRole.Noto_Sans);
                NewGameUIElements.NewImage(border.transform, "Separator", 16, art != null ? 175 : 90, 256, 2, null, NewGameStyle.SEPARATOR);
                IEnumerable<string> rules = choice.RuleDescriptions?.Select(r => r.Value) ??
                    (native != null ? Difficulty.GetEffectLines(native) : Enumerable.Empty<string>());
                RuleList(frame, border.transform, art != null ? 271 : 104, rules);
                ButtonOn(border.gameObject, border, () => { setup.SelectDifficulty(choice.Id); RefreshBorders(); });
                Hover(border.gameObject, over => border.color = over || choice == setup.Difficulty ?
                    NewGameStyle.DIFF_PLATE_BORDER_SELECTED : NewGameStyle.DIFF_PLATE_BORDER_COLOR);
            }
            Pager(frame.prevButton, frame.prevImage, frame.nextButton, frame.nextImage, difficultyPage, 3, choices.Count, Plates);
            RefreshBorders();
        }
        ShowModeOptions(frame);
        Plates(difficultyPage);
        NewGameUIElements.RefreshContinueLook(frame, false);
        Focus(frame.continueButton);
    }

    private void ShowModeOptions(NewGameDifficultyFrame frame)
    {
        var modes = Scene.Content.NewGame.Modes;
        var rows = new[] { frame.skipIntro, frame.endless };
        Button Arrow(Button original, float x)
        {
            var arrow = UnityEngine.Object.Instantiate(original, frame.optionsHost);
            WildNetworkUI.SetRect((RectTransform)arrow.transform, x, 0, 40, 32);
            return arrow;
        }
        var previous = modes.Count > rows.Length ? Arrow(frame.prevButton, 0) : null;
        var next = previous != null ? Arrow(frame.nextButton, 1070) : null;
        void Page(int page)
        {
            int count = Math.Min(rows.Length, modes.Count - page * rows.Length);
            float widthLimit = previous != null ? 470 : 520;
            float width = 0;
            var widths = new float[count];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                row.root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var mode = modes[page * rows.Length + i];
                bool enabled = setup.IsEnabled(mode.Id);
                Wire(row, mode.Title.Value, mode.Description?.Value ?? "", () =>
                {
                    if (setup.TrySetMode(mode.Id, !enabled)) Page(page);
                    else if (!enabled && setup.FirstRun && mode.FirstRunConfirmation != null)
                        ConfirmText(mode.FirstRunConfirmation.Value, () => { setup.TrySetMode(mode.Id, true, true); Page(page); });
                });
                SetCheckbox(row, enabled, !mode.ForcedValue.Value(setup).HasValue);
                row.label.ForceMeshUpdate();
                widths[i] = Mathf.Min(widthLimit, 44 + Mathf.Ceil(row.label.preferredWidth));
                width += widths[i];
            }
            float x = Mathf.Round((1110 - width - Math.Max(0, count - 1) * 64) * .5f);
            for (int i = 0; i < count; i++)
            {
                PositionCheckbox(rows[i], x, widths[i]);
                x += widths[i] + 64;
            }
            if (previous != null)
                Pager(previous, (Image)previous.targetGraphic, next, (Image)next.targetGraphic, page, rows.Length, modes.Count, Page);
        }
        Page(0);
    }
    private static void RuleList(NewGameDifficultyFrame frame, Transform parent, float top, IEnumerable<string> rules)
    {
        var viewport = NewGameUIElements.NewRect(parent, "Rules", 18, top, 248, 643 - top - 16);
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        var list = NewGameUIElements.NewRect(viewport, "Content", 0, 0, 248, 0);
        list.anchorMin = new Vector2(0, 1);
        list.anchorMax = new Vector2(1, 1);
        list.pivot = new Vector2(0, 1);
        list.anchoredPosition = list.sizeDelta = Vector2.zero;
        var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 2;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        foreach (var line in rules)
        {
            var label = NewGameUIElements.NewText(frame, list, "Rule", 0, 0, 248, 35, FontLoader.FontRole.Noto_Sans_Normal,
                16, NewGameStyle.BULLET_TEXT, TextAlignmentOptions.TopLeft, true);
            label.margin = new Vector4(16, 6, 0, 6);
            label.text = line;
            NewGameUIElements.NewImage(label.transform, "Bullet", 0, 14, 4, 4, null, NewGameStyle.BULLET);
        }
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = list;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30;
    }
    private static void Wire(NewGameCheckbox row, string label, string tooltip, Action click)
    {
        row.label.text = label;
        Bind(row.button, click);
        NewGameUIElements.SetTooltip(row.button.gameObject, tooltip);
        Hover(row.button.gameObject, over => row.border.color = over && row.button.interactable ?
            NewGameStyle.DIFF_CHECKBOX_BORDER_HOVER : NewGameStyle.DIFF_CHECKBOX_BORDER);
    }
    private static void PositionCheckbox(NewGameCheckbox row, float x, float width)
    {
        WildNetworkUI.SetRect(row.root, x, 0, width, 32);
        WildNetworkUI.SetRect(row.label.rectTransform, 44, 0, width - 44, 32);
    }
    private static void SetCheckbox(NewGameCheckbox row, bool value, bool enabled)
    {
        row.mark.gameObject.SetActive(value);
        row.button.interactable = enabled;
        row.border.color = NewGameStyle.DIFF_CHECKBOX_BORDER;
        if (row.group != null) row.group.alpha = enabled ? 1 : .3f;
    }
}
