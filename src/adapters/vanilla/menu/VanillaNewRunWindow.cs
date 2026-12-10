using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed partial class VanillaNewRunWindow : VanillaRunPage
{
    private enum Step { Scenario, Perks, Difficulty, CustomDifficulty }
    private Step step;
    private NewGameSetup setup;
    private CustomDifficultyState customDifficulty;
    private bool startingCustomRun;
    private readonly List<string> customDifficultyTooltipLinks = new();
    private (ResourceId Id, StartingScenarioDefinition Definition, StartingScenario Art)[] scenarios;
    private PerkDefinition[] perks;
    private int scenario, scenarioPage, perksPage, selectedPage, difficultyPage;
    private Action cancelConfirmation;
    private NewGamePanelFrame current;

    internal VanillaNewRunWindow(MainMenuScene scene) : base(scene) { }

    protected override void OpenPage()
    {
        setup = Scene.PrepareNewGame();
        var catalog = Scene.Content.NewGame;
        var definitions = catalog.Scenarios.ToDictionary(s => s.Id);
        var ordered = new List<(ResourceId, StartingScenarioDefinition, StartingScenario)>();
        // Include REV13's visible, coming-soon plates and retain the registration order of additional PO scenarios.
        foreach (var art in StartingScenario.GetVisible())
        {
            if (art.IsMod) continue;
            var id = new ResourceId(ResourceId.VanillaSource, "scenario", art.id);
            if (definitions.TryGetValue(id, out var entry) || art.comingSoon)
                ordered.Add((id, entry, art));
            definitions.Remove(id);
        }
        foreach (var entry in catalog.Scenarios)
            if (definitions.ContainsKey(entry.Id)) ordered.Add((entry.Id, entry, null));
        scenarios = ordered.ToArray();
        perks = Scene.Content.Perks.Definitions.Where(p => p.Starting != null)
            .OrderByDescending(p => p.Starting.Cost).ThenBy(p => p.Id.Id, StringComparer.Ordinal)
            .ThenBy(p => p.Id.Source, StringComparer.Ordinal).ToArray();
        scenario = Math.Max(0, Array.FindIndex(scenarios, s => s.Definition?.IsAvailable == true));
        scenarioPage = scenario / 10;
        var defaultMode = catalog.Difficulties.FirstOrDefault(d => d.Id.Equals(new ResourceId("ps", "difficulty", "normal"))) ?? catalog.Difficulties[0];
        setup.SelectDifficulty(defaultMode.Id);
        ShowScenarios();
    }

    private T Page<T>(GameObject prefab, Step next, string heading, string submit, Action proceed) where T : NewGamePanelFrame
    {
        step = next;
        var frame = Frame<T>(prefab);
        current = frame;
        frame.headerTitle.text = string.IsNullOrEmpty(heading) ? string.Empty : MenuText(heading);
        frame.continueLabel.text = MenuText(submit);
        Bind(frame.continueButton, proceed);
        Hover(frame.continueButton.gameObject, hovering => NewGameUIElements.RefreshContinueLook(frame, hovering));
        return frame;
    }

    private static void Hover(GameObject target, Action<bool> action)
    {
        var slot = target.GetComponent<WildNetworkSlot>() ?? target.AddComponent<WildNetworkSlot>();
        slot.onHover = (_, hovering) => action(hovering);
    }

    private static void Clear(RectTransform host)
    {
        for (int i = host.childCount - 1; i >= 0; i--)
        {
            var child = host.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
    }

    private static void Pager(Button back, Image backArt, Button next, Image nextArt, int page, int perPage, int count, Action<int> change)
    {
        NewGameUIElements.SetArrow(back, backArt, page > 0);
        NewGameUIElements.SetArrow(next, nextArt, (long)(page + 1) * perPage < count);
        Bind(back, () => change(page - 1));
        Bind(next, () => change(page + 1));
    }

    private void Confirm(string key, Action accept)
    {
        var menu = MainMenuUIController.Instance;
        current.gameObject.SetActive(false);
        menu.darknessOverlay2.gameObject.SetActive(true);
        void Restore()
        {
            cancelConfirmation = null;
            menu.darknessOverlay2.gameObject.SetActive(false);
            current.gameObject.SetActive(true);
            Focus(current.continueButton);
        }
        cancelConfirmation = () => menu.confirmPanelUIManager.OnNoClick();
        menu.confirmPanelUIManager.OpenPanel(MenuText(key), () => { Restore(); accept(); }, Restore);
        Focus(menu.confirmPanelUIManager.noTMP.GetComponentInParent<Button>());
    }

    public override void Back()
    {
        if (cancelConfirmation != null) { cancelConfirmation(); return; }
        if (step == Step.CustomDifficulty)
        {
            StoreCustomDifficultyState();
            current = null;
            ClearCustomDifficultyLinks();
            ShowDifficulties();
        }
        else if (step == Step.Difficulty) ShowPerks();
        else if (step == Step.Perks) ShowScenarios();
        else base.Back();
    }
    protected override void OnClose()
    {
        if (step == Step.CustomDifficulty && !startingCustomRun) StoreCustomDifficultyState();
        startingCustomRun = false;
        current = null;
        ClearCustomDifficultyLinks();
        if (cancelConfirmation != null) cancelConfirmation();
        base.OnClose();
    }

    internal static Sprite ScenarioIcon(MainMenuScene scene, ResourceId id)
    {
        var registered = scene.Content.NewGame.Scenarios.FirstOrDefault(s => s.Id.Equals(id));
        if (registered?.Icon is ResourceId icon) return scene.Content.Assets.GetSprite(icon);
        if (id.Source != ResourceId.VanillaSource) return null;
        var art = StartingScenario.Get(id.Id);
        var image = IconProvider.Instance?.GetIcon(id.Id);
        if (image != null) return image;
        var skin = CustomUIManager.Instance.newGameSpecializationPrefab.GetComponent<NewGameSpecializationFrame>();
        if (!string.IsNullOrEmpty(art?.iconKey))
            image = skin.FindIcon(art.iconKey) ?? CustomUIManager.Instance.GetSprite(art.iconKey, quiet: true);
        return image ?? skin.FindIcon("icons_" + id.Id) ?? skin.FindIcon("icons_apprentice");
    }

    private void ShowScenarios()
    {
        var frame = Page<NewGameSpecializationFrame>(CustomUIManager.Instance.newGameSpecializationPrefab,
            Step.Scenario, "new_specialization", "new_continue", Continue);
        frame.startWithLabel.text = MenuText("new_start_with");
        var strip = new List<(int Index, Image Image)>(10);
        void Details()
        {
            var entry = scenarios[scenario];
            var def = entry.Definition;
            var art = entry.Art;
            frame.title.text = def?.Title?.Value ?? art?.GetTitle() ?? entry.Id.Id;
            frame.description.text = def?.Description?.Value ?? art?.GetDescription() ?? "";
            frame.tag.text = def?.Tag?.Value ?? art?.GetTag() ?? "";
            frame.tag.color = NewGameStyle.TagColor(art?.tagTone ?? StartingScenario.TagTone.Warning);
            bool showcaseLocked = NewGameData.Instance != null && NewGameData.Instance.isShowcase &&
                art?.startType != NewGameData.StartType.APPRENTICE;
            frame.warning.text = showcaseLocked ? LocHelper.GetLocalizedNewGame("wip") :
                def?.ForceSkipIntro == true ? MenuText("new_intro_unavailable") : "";
            frame.warning.color = NewGameStyle.WARNING;
            frame.continueButton.interactable = def?.IsAvailable == true && !showcaseLocked;
            NewGameUIElements.RefreshContinueLook(frame, false);
            foreach (var slot in strip) slot.Image.sprite = slot.Index == scenario ? frame.slotSelected : frame.slotNormal;
            Clear(frame.bulletsHost);
            var lines = def?.StartingDetails?.Select(t => t.Value) ?? art?.GetStartWith() ?? Enumerable.Empty<string>();
            int n = 0;
            foreach (var value in lines)
            {
                var row = NewGameUIElements.NewRect(frame.bulletsHost, "Starting item", 0, n++ * 39, 902, 35);
                NewGameUIElements.NewImage(row, "Bullet", 0, 15, 4, 4, null, NewGameStyle.BULLET);
                Text(frame, row, "Description", 16, 0, 886, 35, value, 24, NewGameStyle.BULLET_TEXT, TextAlignmentOptions.MidlineLeft);
            }
        }
        void Strip(int page)
        {
            scenarioPage = page;
            strip.Clear();
            Clear(frame.stripSlots);
            int start = page * 10;
            for (int i = start; i < Math.Min(start + 10, scenarios.Length); i++)
            {
                int index = i;
                var image = NewGameUIElements.NewImage(frame.stripSlots, scenarios[i].Id.FullId, (i - start) * 76, 0, 64, 64, frame.slotNormal, Color.white, true);
                var sprite = ScenarioIcon(Scene, scenarios[i].Id);
                if (sprite != null) NewGameUIElements.FitPixelArt(NewGameUIElements.NewImage(image.transform, "Icon", 13, 13, 38, 38, sprite, Color.white), 0, 0, 64, 38);
                else Text(frame, image.transform, "Scenario", 3, 3, 58, 58, scenarios[i].Definition?.Title?.Value ?? scenarios[i].Id.Id, 14,
                    NewGameStyle.BULLET_TEXT, TextAlignmentOptions.Center, true);
                ButtonOn(image.gameObject, image, () => { scenario = index; Details(); });
                strip.Add((index, image));
            }
            Pager(frame.prevButton, frame.prevImage, frame.nextButton, frame.nextImage, page, 10, scenarios.Length, Strip);
            Details();
        }
        void Continue()
        {
            var choice = scenarios[scenario].Definition;
            if (choice == null) return;
            if (setup.TrySelectScenario(choice.Id)) ShowPerks();
            else if (setup.FirstRun && choice.ConfirmOnFirstRun)
                Confirm("first_run_confirm", () => { if (setup.TrySelectScenario(choice.Id, true)) ShowPerks(); });
        }
        Strip(scenarioPage);
        Focus(frame.continueButton);
    }
}
