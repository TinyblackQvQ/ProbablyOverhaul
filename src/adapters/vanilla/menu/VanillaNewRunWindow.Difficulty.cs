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
        static bool IsCustom(DifficultyDefinition option) =>
            option != null && option.Id.Equals(CustomDifficultyContent.CustomDifficultyId);
        void Proceed()
        {
            if (IsCustom(setup.Difficulty))
            {
                ShowCustomDifficulty();
                return;
            }
            Scene.StartRun(setup.CreateRequest());
            Host.Close(this);
        }
        var frame = Page<NewGameDifficultyFrame>(CustomUIManager.Instance.newGameDifficultyPrefab, Step.Difficulty,
            "new_difficulty", IsCustom(setup.Difficulty) ? "new_continue" : "new_start_game", Proceed);
        var choices = Scene.Content.NewGame.Difficulties;
        var borders = new List<(DifficultyDefinition Option, Image Border)>(3);
        void RefreshBorders()
        {
            foreach (var plate in borders)
                plate.Border.color = plate.Option == setup.Difficulty ? NewGameStyle.DIFF_PLATE_BORDER_SELECTED : NewGameStyle.DIFF_PLATE_BORDER_COLOR;
            frame.continueLabel.text = MenuText(IsCustom(setup.Difficulty) ? "new_continue" : "new_start_game");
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
                    (native != null && !choice.HideEffectLines ? Difficulty.GetEffectLines(native) : Enumerable.Empty<string>());
                RuleList(frame, border.transform, art != null ? 271 : 104, rules);
                ButtonOn(border.gameObject, border, () => { setup.SelectDifficulty(choice.Id); RefreshBorders(); });
                Hover(border.gameObject, over => border.color = over || choice == setup.Difficulty ?
                    NewGameStyle.DIFF_PLATE_BORDER_SELECTED : NewGameStyle.DIFF_PLATE_BORDER_COLOR);
            }
            Pager(frame.prevButton, frame.prevImage, frame.nextButton, frame.nextImage, difficultyPage, 3, choices.Count, Plates);
            RefreshBorders();
        }
        void RefreshOptions()
        {
            SetCheckbox(frame.skipIntro, setup.SkipIntro, !setup.Scenario.ForceSkipIntro);
            SetCheckbox(frame.endless, setup.Endless, true);
        }
        Wire(frame.skipIntro, "new_skip_intro", "main_skip_intro_tooltip", () =>
        {
            bool wanted = !setup.SkipIntro;
            if (setup.TrySetSkipIntro(wanted)) RefreshOptions();
            else if (wanted && setup.FirstRun && !setup.Scenario.ForceSkipIntro)
                Confirm("skip_intro_first_run_confirm", () => { setup.TrySetSkipIntro(true, true); RefreshOptions(); });
        });
        Wire(frame.endless, "new_endless_mode", "main_endless_mode_tooltip", () => { setup.Endless = !setup.Endless; RefreshOptions(); });
        frame.skipIntro.label.ForceMeshUpdate();
        frame.endless.label.ForceMeshUpdate();
        float skipWidth = 44 + Mathf.Ceil(frame.skipIntro.label.preferredWidth);
        float endlessWidth = 44 + Mathf.Ceil(frame.endless.label.preferredWidth);
        float x = Mathf.Round((1110 - skipWidth - 64 - endlessWidth) * .5f);
        PositionCheckbox(frame.skipIntro, x, skipWidth);
        PositionCheckbox(frame.endless, x + skipWidth + 64, endlessWidth);
        RefreshOptions();
        Plates(difficultyPage);
        NewGameUIElements.RefreshContinueLook(frame, false);
        Focus(frame.continueButton);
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
        row.label.text = MenuText(label);
        Bind(row.button, click);
        NewGameUIElements.SetTooltip(row.button.gameObject, MenuText(tooltip));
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
