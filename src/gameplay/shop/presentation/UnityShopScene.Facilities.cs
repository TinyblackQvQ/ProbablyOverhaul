using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;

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
    private readonly List<FacilityFace> facilityFaces = new();
    private int facilityLayoutVersion = -1;
    private bool facilityOutside;
    private void MountFacilities()
    {
        var view=AddGrid(ShopArea.Facilities,"Shop facilities",.2f,false);
        view.Root.anchorMin=view.Root.anchorMax=view.Root.pivot=new Vector2(1,1);
        view.Root.anchoredPosition=new Vector2(-12,-62);
        view.Root.gameObject.SetActive(false);
        foreach (var binding in visuals.Facilities)
        {
            var face = new FacilityFace { Id=binding.Key,Draw=binding.Value.Draw };
            face.Refresh=()=>face.Draw(face.Item!=null && !shop.IsOutside ? visuals.SpriteFor(face.Item) : null);
            binding.Value.Bind(()=>{if(face.Item!=null && !shop.IsOutside) OpenItemWindow(ShopArea.Facilities,face.Item);});
            if (binding.Value.Target != null && binding.Value.Target.GetComponent<ShopFixtureDrop>() == null)
                binding.Value.Target.AddComponent<ShopFixtureDrop>().Facility = binding.Key;
            facilityFaces.Add(face);
        }
        facilityLayoutVersion=-1; RefreshFacilities();
    }
    private void RefreshFacilities()
    {
        var view=GetView(ShopArea.Facilities);
        if (view==null || facilityLayoutVersion==view.Grid.PlacementVersion && facilityOutside==shop.IsOutside) return;
        facilityLayoutVersion=view.Grid.PlacementVersion; facilityOutside=shop.IsOutside;
        shop.TryGet<ShopFacilities>(out var facilities);
        foreach (var face in facilityFaces)
        {
            if (face.Item!=null) face.Item.Components.InformationChanged-=face.Refresh;
            face.Item=null;
            facilities?.TryGet(face.Id,out face.Item);
            if (face.Item!=null) face.Item.Components.InformationChanged+=face.Refresh;
            face.Refresh();
        }
        bool hasIndependentFacility=false;
        foreach (var place in view.Grid.Placed)
            if (!visuals.Facilities.ContainsKey(place.Item.Definition.Id)) { hasIndependentFacility=true; break; }
        view.Root.gameObject.SetActive(hasIndependentFacility && !shop.IsOutside);
        if (hasIndependentFacility) RefreshItems(view);
    }
    private void UnbindFacilities()
    {
        foreach (var face in facilityFaces)
            if (face.Item!=null) face.Item.Components.InformationChanged-=face.Refresh;
        facilityFaces.Clear();
    }
}
