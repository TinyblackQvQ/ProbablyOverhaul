using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaPerkArt
{
    internal static Sprite Resolve(PerkDefinition perk, AssetCatalog assets)
    {
        Sprite sprite = null;
        if (perk.Starting?.Icon is ResourceId id) sprite = assets.GetSprite(id);
        else if (perk.Id.Source == ResourceId.VanillaSource) StartingPerkIconLoader.perkIcons.TryGetValue(perk.Id.Id,out sprite);
        if (sprite == null) StartingPerkIconLoader.perkIcons.TryGetValue("default",out sprite);
        return sprite;
    }
}

internal sealed partial class VanillaNewRunWindow
{
    private void ShowPerks()
    {
        var frame = Page<NewGamePerksFrame>(CustomUIManager.Instance.newGamePerksPrefab, Step.Perks,
            "main_starting_perk", "new_continue", () => { if (setup.CanContinueFromPerks) ShowDifficulties(); });
        frame.availableLabel.text = MenuText("main_available_perk").TrimEnd(' ', ':', '：');
        frame.selectedLabel.text = MenuText("main_selected_perk").TrimEnd(' ', ':', '：');
        frame.instruction.text = MenuText(setup.FirstRun ? "main_perk_blocker" : "new_perk_instruction");
        frame.instruction.color = setup.FirstRun ? NewGameStyle.WARNING_DANGER : NewGameStyle.DESCRIPTION;
        var tooltip = NewGamePerkTooltip.Create(frame, frame.transform, frame.perkTooltipLock);
        PerkDefinition shown = null, shownBlocker = null, pendingFocus = null;
        bool focusSelected = false;
        // Only the installed tooltip's display fields are populated. All eligibility and costs come from the draft.
        var labels = new Dictionary<PerkDefinition, StartingPerk>();
        StartingPerk Label(PerkDefinition perk)
        {
            if (labels.TryGetValue(perk, out var label)) return label;
            var option = perk.Starting;
            return labels[perk] = new StartingPerk { id = perk.Id.FullId, cost = option.Cost,
                rawName = option.Title?.Value ?? perk.Id.Id, descriptionProvider = () => option.DisplayDescription ?? "",
                type = option.Disposition switch { PerkDisposition.Positive => StartingPerk.StartingPerkType.POSITIVE,
                    PerkDisposition.Negative => StartingPerk.StartingPerkType.NEGATIVE, _ => StartingPerk.StartingPerkType.NEUTRAL } };
        }
        void Slot(RectTransform host, PerkDefinition perk, float x, float y, bool pickedRow)
        {
            var option = perk.Starting;
            var label = Label(perk);
            bool picked = setup.IsSelected(perk.Id);
            var blocker = !picked && !setup.FirstRun ? setup.SelectedPerks.FirstOrDefault(p =>
                p.Starting.Excludes(perk.Id) || option.Excludes(p.Id)) : null;
            bool enabled = !setup.FirstRun && (pickedRow || !picked && blocker == null);
            var plate = NewGameUIElements.NewImage(host, perk.Id.FullId, x, y, 64, 72, frame.perkSlotNormal, Color.white, true);
            var sprite = VanillaPerkArt.Resolve(perk,Scene.Content.Assets);
            if (sprite != null)
                NewGameUIElements.FitPixelArt(NewGameUIElements.NewImage(plate.transform, "Icon", 0, 0, 64, 64, sprite,
                    blocker != null ? NewGameStyle.PERK_LOCKED : NewGameStyle.PerkColor(label.type)), 0, 0, 64, 64);
            if (blocker != null) NewGameUIElements.NewImage(plate.transform, "Lock", 24, 23, 16, 18, frame.perkSlotLock, Color.white);
            if (!pickedRow && (picked || setup.FirstRun)) plate.gameObject.AddComponent<CanvasGroup>().alpha = .3f;
            var button = ButtonOn(plate.gameObject, plate, () =>
            {
                if (!setup.TryTogglePerk(perk.Id)) return;
                pendingFocus = perk;
                focusSelected = !pickedRow;
                if (focusSelected) selectedPage = (setup.SelectedPerks.Count - 1) / 10;
                else perksPage = Array.IndexOf(perks, perk) / 36;
                tooltip.Hide();
                Refresh();
                pendingFocus = null;
            });
            button.interactable = enabled;
            if (pendingFocus == perk && pickedRow == focusSelected) Focus(button);
            Hover(plate.gameObject, over =>
            {
                if (frame == null || tooltip == null) return;
                plate.sprite = over && enabled ? frame.perkSlotHover : frame.perkSlotNormal;
                if (over)
                {
                    tooltip.transform.SetAsLastSibling();
                    if (shown == perk && shownBlocker == blocker) tooltip.gameObject.SetActive(true);
                    else
                    {
                        shown = perk;
                        shownBlocker = blocker;
                        tooltip.Show(label, blocker == null ? null : Label(blocker));
                    }
                }
                else tooltip.Hide();
            });
        }
        void Refresh()
        {
            Clear(frame.availableSlots);
            Clear(frame.selectedSlots);
            int start = perksPage * 36;
            for (int i = start; i < Math.Min(start + 36, perks.Length); i++)
                Slot(frame.availableSlots, perks[i], (i - start) % 12 * 76, (i - start) / 12 * 80, false);
            int count = setup.SelectedPerks.Count;
            selectedPage = Mathf.Clamp(selectedPage, 0, Math.Max(0, count - 1) / 10);
            int n = Math.Min(10, count - selectedPage * 10);
            float left = (1110 - (64 * n + Math.Max(0, n - 1) * 12)) * .5f;
            for (int i = 0; i < n; i++)
                Slot(frame.selectedSlots, setup.SelectedPerks[selectedPage * 10 + i], left + i * 76, 0, true);
            frame.selectedPrevButton.gameObject.SetActive(count > 10);
            frame.selectedNextButton.gameObject.SetActive(count > 10);
            Pager(frame.prevButton, frame.prevImage, frame.nextButton, frame.nextImage, perksPage, 36, perks.Length,
                page => { perksPage = page; Refresh(); });
            Pager(frame.selectedPrevButton, frame.selectedPrevImage, frame.selectedNextButton, frame.selectedNextImage,
                selectedPage, 10, count, page => { selectedPage = page; Refresh(); });
            frame.pointsCounter.text = MenuText("new_perk_points_available", Counter(setup.RemainingPoints.ToString(), setup.RemainingPoints < 0));
            frame.perksCounter.text = MenuText("new_perk_count", Counter(count + "/" + setup.PerkLimit, count > setup.PerkLimit));
            frame.continueButton.interactable = setup.CanContinueFromPerks;
            NewGameUIElements.RefreshContinueLook(frame, false);
        }
        Refresh();
        Focus(frame.continueButton);
    }

    private static string Counter(string text, bool over) =>
        "<color=#" + ColorUtility.ToHtmlStringRGB(over ? NewGameStyle.PERKS_COUNTER_OVER : NewGameStyle.PERKS_COUNTER_VALUE) + ">" + text + "</color>";
}
