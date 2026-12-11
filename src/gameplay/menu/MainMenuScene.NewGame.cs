using ProbablyOverhaul.Presentation;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class MainMenuScene
{
    private const int ChoicesPerPage = 4;
    private GameObject newGamePanel;
    private NewGameSetup draft;
    private StartingScenarioDefinition scenarioChoice;
    private List<PerkDefinition> startingPerks;
    private Selectable newGameFocus;

    private string SetupText(string key,string english) => resources.UiText?.Invoke(key) ?? english;

    public void OpenNewGame()
    {
        if (newGamePanel != null || settingsPanel != null || !app.CanOpenNewGame) return;
        if (Windows.IsRegistered(NewGameWindowId)) { Windows.Open(NewGameWindowId); return; }
        draft = app.PrepareNewGame();
        startingPerks = new List<PerkDefinition>();
        foreach (var perk in app.Content.Perks.Definitions)
            if (perk.Starting != null) startingPerks.Add(perk);
        foreach (var scenario in app.Content.NewGame.Scenarios)
            if (scenario.IsAvailable) { scenarioChoice = scenario; break; }
        ShowScenarios(0);
    }

    private void ShowScenarios(int page)
    {
        var column = OpenNewGamePage(SetupText("choose_scenario","Choose a starting scenario"));
        var choices = app.Content.NewGame.Scenarios;
        int end = Math.Min((page + 1) * ChoicesPerPage, choices.Count);
        for (int i = page * ChoicesPerPage; i < end; i++)
        {
            var option = choices[i];
            bool selected = ReferenceEquals(option, scenarioChoice);
            Choice(column, MarkSelected(option.Title?.Value ?? option.Id.Id, selected), () => {
                scenarioChoice = option;
                ShowScenarios(page);
            }, CloseNewGame, option.IsAvailable, selected);
        }
        if (scenarioChoice?.Description != null) WindowUI.Text(column, resources.Font, scenarioChoice.Description.Value, 17, 64);
        NewGamePager(column, page, choices.Count, ShowScenarios, CloseNewGame);
        Choice(column, SetupText("setup_next","Continue"), () => {
            if (draft.TrySelectScenario(scenarioChoice.Id)) ShowPerks(0);
            else ConfirmNewGame(SetupText("setup_scenario_confirm","This scenario changes the first-run introduction. Continue?"), () => {
                if (draft.TrySelectScenario(scenarioChoice.Id, true)) ShowPerks(0);
            }, () => ShowScenarios(page));
        }, CloseNewGame, scenarioChoice?.IsAvailable == true);
        Choice(column, SetupText("setup_back","Back"), CloseNewGame, CloseNewGame);
        FocusNewGamePage();
    }

    private void ShowPerks(int page)
    {
        var column = OpenNewGamePage(SetupText("setup_perks","Starting perks"));
        Action back = () => ShowScenarios(0);
        var status = draft.FirstRun ? SetupText("setup_locked_perks","Starting perks unlock after the first run.")
            : Counter("new_perk_points_available","Available points: {0}",draft.RemainingPoints.ToString(),draft.RemainingPoints < 0)
                + "   " + Counter("new_perk_count","Selected: {0}",draft.SelectedPerks.Count + "/" + draft.PerkLimit,draft.SelectedPerks.Count > draft.PerkLimit);
        string Counter(string key,string fallback,string value,bool over)
        {
            var language = app.Content.Texts.ForSource("ps");
            return string.Format(language.TryGet("localization/MainMenu:"+key,out var format) ? format : fallback,
                over ? "<color=#E68784>" + value + "</color>" : value);
        }
        WindowUI.Text(column, resources.Font, status, 20, 36);
        var hint = WindowUI.Text(column, resources.Font, "", 17, 54);
        int end = Math.Min((page + 1) * ChoicesPerPage, startingPerks.Count);
        for (int i = page * ChoicesPerPage; i < end; i++)
        {
            var option = startingPerks[i];
            var label = $"{option.Starting.Title?.Value ?? option.Id.Id} ({option.Starting.Cost})";
            bool selected = draft.IsSelected(option.Id);
            var button = Choice(column, MarkSelected(label, selected), () => {
                draft.TryTogglePerk(option.Id);
                ShowPerks(page);
            }, back, draft.CanTogglePerk(option), selected);
            if (option.Starting.Description != null)
            {
                var help = button.gameObject.AddComponent<PerkOptionHint>();
                help.Target = hint;
                help.Option = option.Starting;
            }
        }
        NewGamePager(column, page, startingPerks.Count, ShowPerks, back);
        Choice(column, SetupText("setup_next","Continue"), () => ShowDifficulties(0), back, draft.CanContinueFromPerks);
        Choice(column, SetupText("setup_back","Back"), back, back);
        FocusNewGamePage();
    }

    private int modePage;
    private void ShowDifficulties(int page, string error = null)
    {
        var column = OpenNewGamePage(SetupText("setup_difficulty","Difficulty and options"));
        Action back = () => ShowPerks(0);
        var difficulties = app.Content.NewGame.Difficulties;
        if (draft.Difficulty == null)
        {
            draft.SelectDifficulty(difficulties[0].Id);
            foreach (var difficulty in difficulties)
                if (difficulty.Id.Source == ResourceId.VanillaSource && difficulty.Id.Id == "normal")
                { draft.SelectDifficulty(difficulty.Id); break; }
        }
        int end = Math.Min((page + 1) * ChoicesPerPage, difficulties.Count);
        for (int i = page * ChoicesPerPage; i < end; i++)
        {
            var option = difficulties[i];
            bool selected = ReferenceEquals(draft.Difficulty, option);
            Choice(column, MarkSelected(option.Title?.Value ?? option.Id.Id, selected), () => {
                draft.SelectDifficulty(option.Id);
                ShowDifficulties(page);
            }, back, preferred: selected);
        }
        if (draft.Difficulty.Description != null) WindowUI.Text(column, resources.Font, draft.Difficulty.Description.Value, 17, 56);
        NewGamePager(column, page, difficulties.Count, next => ShowDifficulties(next), back);
        var modes = app.Content.NewGame.Modes;
        int firstMode = modePage * 2;
        for (int i = firstMode; i < Math.Min(firstMode + 2, modes.Count); i++)
        {
            var mode = modes[i];
            var toggle = WindowUI.Toggle(column, resources.Font, mode.Title.Value, draft.IsEnabled(mode.Id));
            toggle.interactable = !mode.ForcedValue.Value(draft).HasValue;
            toggle.gameObject.AddComponent<MenuCancel>().Callback = back;
            toggle.onValueChanged.AddListener(value =>
            {
                if (draft.TrySetMode(mode.Id, value)) { ShowDifficulties(page); return; }
                if (mode.FirstRunConfirmation != null)
                    ConfirmNewGame(mode.FirstRunConfirmation.Value, () => {
                        draft.TrySetMode(mode.Id, value, true);
                        ShowDifficulties(page);
                    }, () => ShowDifficulties(page));
            });
        }
        if (modes.Count > 2)
            NewGamePager(column, modePage, modes.Count, next => { modePage = next; ShowDifficulties(page); }, back, 2);
        if (error != null) WindowUI.Text(column, resources.Font, error, 17, 36);
        Choice(column, SetupText("setup_start","Start game"), () => SubmitNewGame(page), back);
        Choice(column, SetupText("setup_back","Back"), back, back);
        FocusNewGamePage();
    }

    private void SubmitNewGame(int page)
    {
        try { app.StartNewGame(draft.CreateRequest()); }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (newGamePanel != null) ShowDifficulties(page, SetupText("setup_error","Could not start the game."));
            return;
        }
        CloseNewGame();
    }

    private void ConfirmNewGame(string message, Action accept, Action cancel)
    {
        var column = OpenNewGamePage(SetupText("setup_confirm_title","Confirm choice"));
        WindowUI.Text(column, resources.Font, message, 22, 68);
        Choice(column, SetupText("setup_cancel","Cancel"), cancel, cancel);
        Choice(column, SetupText("setup_confirm","Confirm"), accept, cancel);
        FocusNewGamePage();
    }

    private RectTransform OpenNewGamePage(string title)
    {
        RemoveNewGamePanel();
        ActionsRoot.gameObject.SetActive(false);
        newGamePanel = WindowUI.Panel(OverlayRoot, title);
        var column = WindowUI.Column(newGamePanel.transform, title, 680, 680);
        WindowUI.Text(column, resources.Font, title, 28, 48);
        newGameFocus = null;
        return column;
    }

    private Button Choice(Transform parent, string label, Action action, Action back, bool enabled = true, bool preferred = false)
    {
        var button = resources.Button(parent, label, action);
        button.interactable = enabled;
        button.gameObject.AddComponent<MenuCancel>().Callback = back;
        if (enabled && (newGameFocus == null || preferred)) newGameFocus = button;
        return button;
    }

    private void NewGamePager(Transform parent, int page, int count, Action<int> show, Action back, int perPage = ChoicesPerPage)
    {
        if (count <= perPage) return;
        var pager = new GameObject("Pages", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        pager.transform.SetParent(parent, false);
        pager.GetComponent<HorizontalLayoutGroup>().spacing = 12;
        pager.GetComponent<LayoutElement>().preferredHeight = 48;
        Choice(pager.transform, SetupText("setup_previous","Previous"), () => show(page - 1), back, page > 0);
        Choice(pager.transform, SetupText("setup_page_next","Next"), () => show(page + 1), back, (page + 1) * perPage < count);
    }

    private static string MarkSelected(string title, bool selected) => selected ? "✓ " + title : title;

    private void FocusNewGamePage()
    {
        if (newGameFocus == null) return;
        newGamePanel.AddComponent<MenuFocus>().Preferred = newGameFocus;
        EventSystem.current.SetSelectedGameObject(newGameFocus.gameObject);
    }

    private void RemoveNewGamePanel()
    {
        if (newGamePanel == null) return;
        newGamePanel.SetActive(false);
        UnityEngine.Object.Destroy(newGamePanel);
        newGamePanel = null;
    }

    private void CloseNewGame()
    {
        if (draft == null) return;
        RemoveNewGamePanel();
        newGameFocus = null;
        modePage = 0;
        draft = null;
        scenarioChoice = null;
        startingPerks = null;
        ActionsRoot.gameObject.SetActive(true);
        EventSystem.current.SetSelectedGameObject(firstAction.gameObject);
    }
}

internal sealed class PerkOptionHint : MonoBehaviour, IPointerEnterHandler, ISelectHandler
{
    internal TMP_Text Target;
    internal StartingPerkOption Option;

    public void OnPointerEnter(PointerEventData eventData) => Target.text = Option.DisplayDescription;
    public void OnSelect(BaseEventData eventData) => Target.text = Option.DisplayDescription;
}
