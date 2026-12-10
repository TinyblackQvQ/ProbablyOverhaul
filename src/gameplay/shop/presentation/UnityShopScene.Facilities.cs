using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Presentation;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private sealed class FacilityFace
    {
        internal ResourceId Id;
        internal IGameItem Item;
        internal Action<Sprite> Draw;
        internal Action Refresh;
    }
    private readonly Dictionary<ResourceId,FacilityFace> facilityFaces = new();
    private readonly List<(Image Icon, GameObject Slot)> facilityDockSlots = new();
    private RectTransform facilityDock;
    private int facilityLayoutVersion = -1;
    private bool facilityOutside;
    private void MountFacilities(ShopWindowLayout layout)
    {
        var view=AddGrid(ShopArea.Facilities,"Shop facilities",.2f,false);
        view.Root.gameObject.SetActive(false);
        foreach (var binding in visuals.Facilities)
        {
            var face = new FacilityFace { Id=binding.Key,Draw=binding.Value.Draw };
            face.Refresh=()=>face.Draw(face.Item!=null && !shop.IsOutside ? visuals.SpriteFor(face.Item) : null);
            binding.Value.Bind(() =>
            {
                var itemTarget = face.Item != null ? new ShopWindowTarget(ShopArea.Facilities, face.Item) : null;
                if (TryUseQuickToolControl(binding.Key.FullId, itemTarget)) return;
                if (face.Item != null && !shop.IsOutside) OpenItemWindow(ShopArea.Facilities, face.Item);
            });
            if (binding.Value.Target != null && binding.Value.Target.GetComponent<ShopFixtureDrop>() == null)
                binding.Value.Target.AddComponent<ShopFixtureDrop>().Facility = binding.Key;
            if (binding.Value.Target != null && binding.Value.Target.GetComponent<ShopFixtureHint>() == null)
            {
                var hint = binding.Value.Target.AddComponent<ShopFixtureHint>();
                hint.Prompt = FixturePrompt.Caption;
                hint.CustomControlId = binding.Key;
                hint.Caption = () => face.Item != null && !shop.IsOutside ? face.Item.DisplayName : null;
                hint.Hover = HoverFixture;
                customHints.Add(hint);
            }
            facilityFaces.Add(face.Id,face);
        }
        if (shop.TryGet<IShopWaterSourceSelector>(out var supply))
        {
            layout.Faucet = MountPlumbing(ShopWaterSupply.Fixture,"Water tap",_ =>
                supply.ReadActiveFixtureText(shop.Texts), visuals.DrawPlumbing);
            layout.Drain = MountPlumbing(ShopWaterSupply.DrainFixture,"Drain",item => item.Description);
        }
        facilityLayoutVersion=-1; RefreshFacilities();
    }

    private RectTransform MountPlumbing(ResourceId id,string name,Func<IGameItem,string> caption,Action<bool> surrounding = null)
    {
        var rect = WindowUI.Box(root,name,0,0,0,0);
        var face = new FacilityFace { Id = id };
        var icon = WindowUI.Image(rect,null,Color.white);
        icon.raycastTarget = true;
        rect.gameObject.AddComponent<ShopFixtureDrop>().Facility = id;
        var hint = rect.gameObject.AddComponent<ShopFixtureHint>();
        hint.Caption = () => face.Item == null ? null : caption(face.Item);
        hint.Hover = HoverFixture;
        face.Refresh = CoalesceUi(() =>
        {
            if (rect == null) return;
            surrounding?.Invoke(face.Item != null);
            bool visible = face.Item != null && !shop.IsOutside;
            if (rect.gameObject.activeSelf != visible) rect.gameObject.SetActive(visible);
            if (face.Item == null) return;
            var sprite = visuals.SpriteFor(face.Item);
            if (!ReferenceEquals(icon.sprite, sprite)) icon.sprite = sprite;
            if (sprite != null && rect.sizeDelta != sprite.rect.size) rect.sizeDelta = sprite.rect.size;
        });
        var button = WindowUI.Button(rect,icon,() =>
        {
            var itemTarget = face.Item != null ? new ShopWindowTarget(ShopArea.Facilities, face.Item) : null;
            if (TryUseQuickToolControl(id.FullId, itemTarget)) return;
            if (quickTool != null && face.Item != null)
                shop.DropOn(quickTool, itemTarget);
        });
        button.transition = Selectable.Transition.None;
        rect.gameObject.AddComponent<PlumbingRightClick>().Action = position =>
        {
            if (face.Item != null && !shop.IsOutside && !CancelSecondaryAction())
                ShowItemMenu(new ShopWindowTarget(ShopArea.Facilities, face.Item), position, rect);
        };
        ShopHoverOutline.Bind(button,spriteHighlight);
        facilityFaces.Add(face.Id,face);
        return rect;
    }
    private void RefreshFacilities()
    {
        var view=GetView(ShopArea.Facilities);
        if (view==null || facilityLayoutVersion==view.Grid.PlacementVersion && facilityOutside==shop.IsOutside) return;
        facilityLayoutVersion=view.Grid.PlacementVersion; facilityOutside=shop.IsOutside;
        shop.TryGet<ShopFacilities>(out var facilities);
        foreach (var face in facilityFaces.Values)
        {
            if (face.Item!=null) face.Item.Components.InformationChanged-=face.Refresh;
            face.Item=null;
            facilities?.TryGet(face.Id,out face.Item);
            if (face.Item!=null) face.Item.Components.InformationChanged+=face.Refresh;
            face.Refresh();
        }
        view.ItemImages.Clear();
        ClearFacilityDock();
        var independent = new List<IGameItem>();
        foreach (var place in view.Grid.Placed)
            if (!facilityFaces.ContainsKey(place.Item.Definition.Id))
                independent.Add(place.Item);
        view.Root.gameObject.SetActive(false);
        if (independent.Count > 0 && !shop.IsOutside)
            BuildFacilityDock(view, independent);
    }

    private void ClearFacilityDock()
    {
        foreach (var (icon, slot) in facilityDockSlots)
        {
            if (icon != null) itemLayers?.Show(icon, null);
            if (slot != null)
            {
                slot.SetActive(false);
                UnityEngine.Object.Destroy(slot);
            }
        }
        facilityDockSlots.Clear();
        if (facilityDock != null) facilityDock.gameObject.SetActive(false);
    }

    private void BuildFacilityDock(GridView view, List<IGameItem> items)
    {
        const int slotSize = 36, slotGap = 4, pad = 6;
        if (facilityDock == null)
        {
            facilityDock = WindowUI.Box(root, "Shop facility dock", 0, 0, 0, 0);
            facilityDock.anchorMin = facilityDock.anchorMax = facilityDock.pivot = new Vector2(1f, 0f);
            facilityDock.anchoredPosition = new Vector2(-10f, 10f);
            var backing = WindowUI.Image(WindowUI.Stretch(facilityDock, "Backing"), null, visuals.WindowPanelColor);
            backing.raycastTarget = true;
            if (visuals.WindowFrame != null)
            {
                var frame = WindowUI.Image(WindowUI.Stretch(facilityDock, "Frame"), visuals.WindowFrame, Color.white);
                frame.type = Image.Type.Sliced;
            }
            facilityDock.gameObject.AddComponent<ShopPaperDrag>();
            if (windowLayer != null && facilityDock.GetSiblingIndex() >= windowLayer.GetSiblingIndex())
                facilityDock.SetSiblingIndex(Math.Max(0, windowLayer.GetSiblingIndex() - 1));
        }

        int totalWidth = pad * 2 + items.Count * slotSize + Math.Max(0, items.Count - 1) * slotGap;
        int totalHeight = pad * 2 + slotSize;
        facilityDock.sizeDelta = new Vector2(totalWidth, totalHeight);
        facilityDock.gameObject.SetActive(true);

        for (int i = 0; i < items.Count; i++)
        {
            var facility = items[i];
            int x = pad + i * (slotSize + slotGap);
            var slot = RegionAt(facilityDock, "Facility " + facility.Definition.Id.Id, x, pad, slotSize, slotSize);
            var cellBg = WindowUI.Image(slot, visuals.MachineSkin?.Flat, visuals.MachineSkin?.SocketColor ?? new Color(0.18f, 0.2f, 0.24f, 0.9f));
            cellBg.raycastTarget = true;

            var iconRect = WindowUI.Stretch(slot, "Icon");
            iconRect.offsetMin = new Vector2(3, 3);
            iconRect.offsetMax = new Vector2(-3, -3);
            var icon = WindowUI.Image(iconRect, visuals.SpriteFor(facility), Color.white);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            view.ItemImages[facility] = icon;
            itemLayers.Show(icon, facility);

            slot.gameObject.AddComponent<ShopFixtureDrop>().Facility = facility.Definition.Id;
            var hint = slot.gameObject.AddComponent<ShopFixtureHint>();
            hint.CustomControlId = facility.Definition.Id;
            hint.Caption = () => facility.DisplayName;
            hint.Hover = HoverFixture;

            var button = WindowUI.Button(slot, cellBg, () =>
            {
                if (shop.IsOutside || facility.Lifecycle != ItemLifecycle.Alive) return;
                var itemTarget = new ShopWindowTarget(ShopArea.Facilities, facility);
                if (TryUseQuickToolControl(facility.Definition.Id.FullId, itemTarget)) return;
                if (quickTool != null) { shop.DropOn(quickTool, itemTarget); return; }
                OpenItemWindow(ShopArea.Facilities, facility);
            });
            button.transition = Selectable.Transition.None;
            ShopHoverOutline.Bind(button);
            facilityDockSlots.Add((icon, slot.gameObject));
        }
    }

    private void UnbindFacilities()
    {
        ClearFacilityDock();
        foreach (var face in facilityFaces.Values)
            if (face.Item!=null) face.Item.Components.InformationChanged-=face.Refresh;
        facilityFaces.Clear();
    }
}

internal sealed class PlumbingRightClick : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
{
    internal Action<Vector2> Action { get; set; }
    public void OnPointerClick(UnityEngine.EventSystems.PointerEventData data)
    {
        if (data.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
            Action?.Invoke(data.position);
    }
}
