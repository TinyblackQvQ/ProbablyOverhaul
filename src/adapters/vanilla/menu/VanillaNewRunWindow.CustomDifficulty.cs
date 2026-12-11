using System;
using System.Collections.Generic;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed partial class VanillaNewRunWindow
{
    private sealed class CustomDifficultyRow
    {
        internal DifficultySettingDefinition Setting;
        internal CustomUIElement Label;
        internal CustomUIElement Input;
        internal CustomUIElement Slider;
        internal CustomUIElement Toggle;
        internal Color NormalColor;
    }

    private const float CustomContentX = 80f;
    private const float CustomContentY = 116f;
    private const float CustomContentW = 900f;
    private const float CustomContentH = 655f;
    private const float CustomNameY = 793f;
    private const float CustomNameH = 64f;
    private const float CustomNameFontSize = 36f;
    private const float CustomSideButtonW = 160f;
    private const float CustomSideButtonGap = 12f;
    private const float CustomStatusX = 695f;
    private const float CustomStatusW = 285f;
    private const float CustomStatusFontSize = 18f;
    private const float CustomInputWidth = 96f;
    private const float CustomSliderWidth = 240f;
    private const float CustomPresetButtonWidth = 170f;
    private const float CustomSectionGap = 12f;
    private const int CustomSeparatorPadding = 2;
    private const string CustomTooltipLinkPrefix = "customdiff:";
    private static readonly Color CustomChangedColor = new Color32(255, 240, 155, 255);

    private void ShowCustomDifficulty()
    {
        var manager = CustomUIManager.Instance;
        if (manager == null || manager.newGameDifficultyPrefab == null)
        {
            Debug.LogError("[VanillaNewRunWindow] CustomUIManager.newGameDifficultyPrefab is unavailable.");
            return;
        }

        LoadCustomDifficultyState();
        ClearCustomDifficultyLinks();
        startingCustomRun = false;

        var frame = Page<NewGameDifficultyFrame>(manager.newGameDifficultyPrefab, Step.CustomDifficulty,
            null, "new_start_game", StartCustomDifficultyRun);
        frame.headerTitle.text = CustomText("difficulty_custom_window_title", "Custom Difficulty");
        bool IsActivePage() => step == Step.CustomDifficulty && ReferenceEquals(current, frame);
        if (frame.platesHost != null) frame.platesHost.gameObject.SetActive(false);
        if (frame.prevButton != null) frame.prevButton.gameObject.SetActive(false);
        if (frame.nextButton != null) frame.nextButton.gameObject.SetActive(false);
        if (frame.optionsHost != null) frame.optionsHost.gameObject.SetActive(false);

        var rows = new List<CustomDifficultyRow>(customDifficulty.Settings.Count);
        CustomUIElement changedLabel = null;
        CustomUIElement achievementsNote = null;
        CustomUIElement nameLabel = null;
        TextMeshProUGUI statusText = null;

        void SetStatus(string text)
        {
            if (statusText != null) statusText.text = text ?? string.Empty;
        }

        void RefreshRowLook(CustomDifficultyRow row)
        {
            if (row.Label?.text != null)
                row.Label.text.color = customDifficulty.IsChanged(row.Setting) ? CustomChangedColor : row.NormalColor;
        }

        void WriteRow(CustomDifficultyRow row, float value)
        {
            row.Toggle?.SetBool(value >= 0.5f);
            row.Input?.SetString(DifficultySettingDefinition.Format(value));
            row.Slider?.SetFloat(row.Setting.ToStepIndex(value));
            RefreshRowLook(row);
        }

        void RefreshLinkedRows(CustomDifficultyRow changed)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var other = rows[i];
                if (!ReferenceEquals(other, changed) && !string.IsNullOrEmpty(other.Setting.FloorSettingKey))
                    WriteRow(other, customDifficulty.GetValue(other.Setting));
            }
        }

        void RefreshSummary()
        {
            nameLabel?.SetText(CustomText("difficulty_custom_note_name", "Plays as: {0}", customDifficulty.DisplayTitle));
            changedLabel?.SetText(CustomText("difficulty_custom_note_changed", "Settings changed: {0}", customDifficulty.ChangedCount()));
            achievementsNote?.SetVisible(!customDifficulty.MatchedPresetId.HasValue);
        }

        void RefreshAll()
        {
            for (int i = 0; i < rows.Count; i++)
                WriteRow(rows[i], customDifficulty.GetValue(rows[i].Setting));
            RefreshSummary();
        }

        var contentBuilder = CreateCustomBuilder(manager, frame.panel, "content",
            CustomContentX, CustomContentY, CustomContentW, CustomContentH, TextAnchor.UpperLeft);
        if (contentBuilder != null)
        {
            contentBuilder.BeginRow(8f, TextAnchor.MiddleLeft);
            contentBuilder.AddLabel(CustomText("difficulty_custom_start_from", "Start from:"));
            foreach (var presetId in customDifficulty.Presets)
            {
                if (!Scene.Content.NewGame.TryGetDifficulty(presetId, out var preset)) continue;
                string key = presetId.Id;
                contentBuilder.AddButton(preset.Title?.Value ?? key, () =>
                {
                    if (!IsActivePage()) return;
                    NewGameUIElements.PlayClick();
                    customDifficulty.ResetToPreset(presetId);
                    RefreshAll();
                    SetStatus(string.Empty);
                });
                contentBuilder.Last.SetFixedWidth(CustomPresetButtonWidth);
            }
            contentBuilder.AddFlexibleSpace();
            contentBuilder.End();

            contentBuilder.BeginRow(8f, TextAnchor.MiddleLeft);
            contentBuilder.AddLabel(string.Empty);
            changedLabel = contentBuilder.Last;
            contentBuilder.AddFlexibleSpace();
            contentBuilder.AddWarning(CustomText("difficulty_custom_note_achievements", "Achievements are disabled"));
            achievementsNote = contentBuilder.Last;
            contentBuilder.End();

            contentBuilder.AddSeparator(null, CustomSeparatorPadding);
            contentBuilder.BeginScrollFlexible();
            foreach (var section in customDifficulty.Sections)
            {
                bool started = false;
                foreach (var setting in customDifficulty.Settings)
                {
                    if (!string.Equals(setting.SectionKey, section.Key, StringComparison.Ordinal)) continue;
                    if (!started)
                    {
                        started = true;
                        contentBuilder.BeginRow(4f, TextAnchor.MiddleLeft);
                        contentBuilder.AddHeader(SectionLabel(section));
                        contentBuilder.End();
                        contentBuilder.AddSeparator(null, CustomSeparatorPadding);
                    }
                    AddCustomSettingRow(contentBuilder, setting, rows,
                        (row, index) =>
                        {
                            if (!IsActivePage()) return;
                            float updated = customDifficulty.SetValue(row.Setting, row.Setting.FromStepIndex(index));
                            WriteRow(row, updated);
                            RefreshLinkedRows(row);
                            RefreshSummary();
                            SetStatus(string.Empty);
                        },
                        (row, text) =>
                        {
                            if (!IsActivePage()) return;
                            float updated = row.Setting.TryParseInput(text, out float parsed)
                                ? customDifficulty.SetValue(row.Setting, parsed)
                                : customDifficulty.GetValue(row.Setting);
                            WriteRow(row, updated);
                            RefreshLinkedRows(row);
                            RefreshSummary();
                            SetStatus(string.Empty);
                        },
                        (row, enabled) =>
                        {
                            if (!IsActivePage()) return;
                            customDifficulty.SetValue(row.Setting, enabled ? 1f : 0f);
                            RefreshRowLook(row);
                            RefreshSummary();
                            SetStatus(string.Empty);
                        });
                }
                if (started) contentBuilder.AddSpace(CustomSectionGap);
            }
            contentBuilder.End();
        }

        var nameBuilder = CreateCustomBuilder(manager, frame.panel, "name",
            CustomContentX, CustomNameY, CustomContentW, CustomNameH, TextAnchor.MiddleCenter);
        if (nameBuilder != null)
        {
            nameBuilder.BeginRow(0f, TextAnchor.MiddleCenter);
            nameBuilder.AddFlexibleSpace();
            nameBuilder.AddLabel(string.Empty);
            nameLabel = nameBuilder.Last;
            nameBuilder.AddFlexibleSpace();
            nameBuilder.End();
            if (nameLabel?.text != null)
            {
                nameLabel.text.enableAutoSizing = false;
                nameLabel.text.fontSize = CustomNameFontSize;
                nameLabel.text.alignment = TextAlignmentOptions.Center;
                nameLabel.text.enableWordWrapping = false;
                nameLabel.text.overflowMode = TextOverflowModes.Overflow;
            }
        }

        NewGameCommonButton.Build(frame, frame.panel, "ImportButton", CustomContentX, 891f, CustomSideButtonW, 42f,
            CustomText("difficulty_custom_import", "Import"), () =>
            {
                if (!IsActivePage()) return;
                NewGameUIElements.PlayClick();
                if (customDifficulty.TryImport(GUIUtility.systemCopyBuffer))
                {
                    RefreshAll();
                    SetStatus(CustomText("difficulty_custom_import_done", "Settings imported from the clipboard."));
                }
                else
                {
                    SetStatus(string.Empty);
                }
            });
        NewGameCommonButton.Build(frame, frame.panel, "ExportButton",
            CustomContentX + CustomSideButtonW + CustomSideButtonGap, 891f, CustomSideButtonW, 42f,
            CustomText("difficulty_custom_export", "Export"), () =>
            {
                if (!IsActivePage()) return;
                NewGameUIElements.PlayClick();
                GUIUtility.systemCopyBuffer = customDifficulty.Export();
                SetStatus(CustomText("difficulty_custom_export_done", "Settings copied to the clipboard."));
            });
        statusText = NewGameUIElements.NewText(frame, frame.panel, "Status", CustomStatusX, 891f, CustomStatusW, 42f,
            FontLoader.FontRole.Noto_Sans_Normal, CustomStatusFontSize, NewGameStyle.CREDITS_TEXT,
            TextAlignmentOptions.MidlineLeft, true);
        WildNetworkUI.AutoSize(statusText, 12f);
        statusText.text = string.Empty;

        frame.continueButton.interactable = true;
        NewGameUIElements.RefreshContinueLook(frame, false);
        RefreshAll();
        Focus(frame.continueButton);
    }

    private void AddCustomSettingRow(CustomUIBuilder builder, DifficultySettingDefinition setting,
        List<CustomDifficultyRow> rows, Action<CustomDifficultyRow, float> onSlider,
        Action<CustomDifficultyRow, string> onInput, Action<CustomDifficultyRow, bool> onToggle)
    {
        var row = new CustomDifficultyRow { Setting = setting };
        string label = SettingLabel(setting);
        if (setting.Tooltip != null)
        {
            string linkId = CustomTooltipLinkPrefix + setting.Key;
            TMPIconHover.CustomLinks[linkId] = () => SettingTooltip(setting);
            customDifficultyTooltipLinks.Add(linkId);
            label += " <link=\"" + linkId + "\"><sprite name=\"info\" tint=1></link>";
        }

        builder.BeginRow(4f, TextAnchor.MiddleLeft);
        builder.AddLabel(label);
        row.Label = builder.Last;
        row.NormalColor = row.Label?.text != null ? row.Label.text.color : Color.white;
        builder.AddFlexibleSpace();

        float value = customDifficulty.GetValue(setting);
        if (setting.Kind == DifficultySettingKind.Toggle)
        {
            builder.AddToggle(string.Empty, value >= 0.5f, enabled => onToggle(row, enabled));
            row.Toggle = builder.Last;
        }
        else
        {
            builder.AddInput(string.Empty, DifficultySettingDefinition.Format(value), text => onInput(row, text));
            row.Input = builder.Last;
            row.Input.SetFixedWidth(CustomInputWidth);
            if (row.Input.input != null) row.Input.input.characterLimit = DifficultySettingDefinition.InputCharacterLimit;
            builder.AddSlider(0f, setting.StepCount, setting.ToStepIndex(value), index => onSlider(row, index), wholeNumbers: true);
            row.Slider = builder.Last;
            row.Slider.SetFixedWidth(CustomSliderWidth);
        }

        builder.End();
        rows.Add(row);
    }

    private void StartCustomDifficultyRun()
    {
        if (step != Step.CustomDifficulty || startingCustomRun) return;
        startingCustomRun = true;
        StoreCustomDifficultyState();
        current = null;
        ClearCustomDifficultyLinks();
        try
        {
            setup.SelectCustomDifficulty(CustomDifficultyContent.CustomDifficultyId, customDifficulty.ExportForRun());
            Scene.StartRun(setup.CreateRequest());
            Host.Close(this);
        }
        catch
        {
            startingCustomRun = false;
            throw;
        }
    }

    private void LoadCustomDifficultyState()
    {
        customDifficulty ??= CustomDifficultyContent.CreateState(Scene.Content.NewGame, Scene.Content.Results);
        customDifficulty.OnDiagnostic ??= Debug.LogError;
        try
        {
            string saved = NewGameData.Instance != null ? NewGameData.Instance.customDifficultyCode : null;
            if (string.IsNullOrEmpty(saved)) saved = SaveFiles.IndexLoad(CustomDifficultyState.MenuIndexKey, string.Empty);
            if (!customDifficulty.TryImport(saved)) customDifficulty.ResetToPreset("normal");
        }
        catch (Exception ex)
        {
            Debug.LogError("[VanillaNewRunWindow] Loading custom difficulty state failed: " + ex);
            customDifficulty.ResetToPreset("normal");
        }
    }

    private void StoreCustomDifficultyState()
    {
        if (customDifficulty == null) return;
        try
        {
            string code = customDifficulty.Export();
            if (NewGameData.Instance != null) NewGameData.Instance.customDifficultyCode = code;
            SaveFiles.IndexSave(CustomDifficultyState.MenuIndexKey, code);
        }
        catch (Exception ex)
        {
            Debug.LogError("[VanillaNewRunWindow] Saving custom difficulty state failed: " + ex);
        }
    }

    private void ClearCustomDifficultyLinks()
    {
        for (int i = 0; i < customDifficultyTooltipLinks.Count; i++)
            TMPIconHover.CustomLinks.Remove(customDifficultyTooltipLinks[i]);
        customDifficultyTooltipLinks.Clear();
    }

    private static CustomUIBuilder CreateCustomBuilder(CustomUIManager manager, Transform panel, string name,
        float x, float y, float width, float height, TextAnchor alignment)
    {
        var rect = NewGameUIElements.NewRect(panel, name, x, y, width, height);
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f;
        layout.childAlignment = alignment;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return manager.BuildInto(rect, useMetaPrefabs: true, "new_game_custom_difficulty_" + name);
    }

    private static string SectionLabel(DifficultySectionDefinition section) =>
        section.Label?.Value ?? section.Key;

    private static string SettingLabel(DifficultySettingDefinition setting) =>
        setting.Label?.Value ?? setting.Key;

    private static string SettingTooltip(DifficultySettingDefinition setting) =>
        setting.Tooltip?.Value ?? string.Empty;

    private static string CustomText(string key, string english, params object[] args) =>
        LocHelper.GetLocalizedOrDefault("MainMenu", key, english, args);
}
