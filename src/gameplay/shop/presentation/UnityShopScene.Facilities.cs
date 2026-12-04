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

public sealed partial class UnityShopScene
{
    private sealed class FacilityFace
    {
        internal ResourceId Id;
        internal IGameItem Item;
        internal Action<Sprite> Draw;
        internal Action Refresh;
    }
    private readonly Dictionary<ResourceId,FacilityFace> facilityFaces = new();
    private int facilityLayoutVersion = -1;
    private bool facilityOutside;
    private void MountFacilities(ShopWindowLayout layout)
    {
        var view=AddGrid(ShopArea.Facilities,"Shop facilities",.2f,false);
        view.Root.anchorMin=view.Root.anchorMax=view.Root.pivot=new Vector2(1,1);
        view.Root.anchoredPosition=new Vector2(-12,-62);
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
            facilityFaces.Add(face.Id,face);
        }
        if (shop.TryGet<ShopWaterSupply>(out var supply))
        {
            var gutterHint = shop.Texts.Bind(ShopWaterSupply.Gutter,"fixture");
            var rustHint = shop.Texts.Bind(ShopWaterSupply.Rust,"fixture");
            layout.Faucet = MountPlumbing(ShopWaterSupply.Fixture,"Water tap",_ =>
                supply.Tier.Value >= 2 ? rustHint.Value : gutterHint.Value, visuals.DrawPlumbing);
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
        face.Refresh = () =>
        {
            surrounding?.Invoke(face.Item != null);
            rect.gameObject.SetActive(face.Item != null && !shop.IsOutside);
            if (face.Item == null) return;
            icon.sprite = visuals.SpriteFor(face.Item);
            if (icon.sprite != null) rect.sizeDelta = icon.sprite.rect.size;
        };
        var button = WindowUI.Button(rect,icon,() =>
        {
            var itemTarget = face.Item != null ? new ShopWindowTarget(ShopArea.Facilities, face.Item) : null;
            if (TryUseQuickToolControl(id.FullId, itemTarget)) return;
            if (quickTool != null && face.Item != null)
                shop.DropOn(quickTool, itemTarget);
        });
        button.transition = Selectable.Transition.None;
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
        bool hasIndependentFacility=false;
        foreach (var place in view.Grid.Placed)
            if (!facilityFaces.ContainsKey(place.Item.Definition.Id)) { hasIndependentFacility=true; break; }
        view.Root.gameObject.SetActive(hasIndependentFacility && !shop.IsOutside);
        if (hasIndependentFacility) RefreshItems(view);
    }
    private void UnbindFacilities()
    {
        foreach (var face in facilityFaces.Values)
            if (face.Item!=null) face.Item.Components.InformationChanged-=face.Refresh;
        facilityFaces.Clear();
    }
}
