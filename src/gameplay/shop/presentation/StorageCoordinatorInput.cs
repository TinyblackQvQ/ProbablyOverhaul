using ProbablyOverhaul.Dialogue;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private readonly ConditionalWeakTable<IGameItem,int[]> lastStorageTabs = new();

    private static int[] CaptureStorageTabs(RectTransform surface)
    {
        if (!surface) return Array.Empty<int>();
        var groups = surface.GetComponentsInChildren<WindowTabSelection>(true);
        if (groups.Length == 0) return Array.Empty<int>();
        var indices = new int[groups.Length];
        for (int i = 0; i < groups.Length; i++) indices[i] = groups[i].Selected;
        return indices;
    }
    private void RememberStorageTabs(IGameItem item, RectTransform surface)
    {
        if (!surface) return;
        var tabs = CaptureStorageTabs(surface);
        if (tabs.Length == 0) return;
        lastStorageTabs.Remove(item); lastStorageTabs.Add(item,tabs);
    }
    private RectTransform StorageSurface(IGameItem item)
    {
        if (openInventories.TryGetValue(item,out var inventory)) return inventory.Frame.Surface;
        if (customWindows.TryGetValue(item,out var panel)) return panel.Surface;
        if (componentWindows.TryGetValue(item,out var window) && window.Window is IPositionedWindow hosted) return hosted.Surface;
        return readingTarget?.Item == item ? (customBookWindow as IPositionedWindow)?.Surface ?? (paperWindow as IPositionedWindow)?.Surface ?? documentWindow?.Root : null;
    }
    internal StoragePickResult CoordinatorPick(IGameItem owner,StoragePreset preset,IGameItem item,bool apply)
    {
        var coordinator = preset?.Coordinator;
        if (coordinator == null || coordinator.Owner != owner || !shop.Player.HeldItems.Contains(owner)) return StoragePickResult.Unavailable;
        var verdict = coordinator.Verdict(preset,item);
        if (verdict != StoragePickResult.Available) return verdict;
        var target = shop.StorageWindowTarget(item);
        if (target == null || !shop.Get<ShopItemActions>().CanOpenWindow(target)) return StoragePickResult.Unavailable;
        if (apply)
        {
            var window = StorageSurface(item);
            IReadOnlyList<int> tabs;
            if (item.TryGet<IItemContentTabs>(out var model))
            {
                var indices = new int[model.GroupCount];
                for (int i=0;i<indices.Length;i++) indices[i] = model.Selected(i);
                tabs = indices;
            }
            else tabs = window ? CaptureStorageTabs(window) : lastStorageTabs.TryGetValue(item,out var saved) ? saved : null;
            if (!coordinator.TryBind(preset,item,tabs)) return StoragePickResult.Unavailable;
        }
        return StoragePickResult.Available;
    }
    internal bool HandleStorageHotkeys()
    {
        if (!Input.anyKeyDown || shop.Get<DialogueSession>().Current?.Choices?.Count > 0 || shop.Player.Runtime == null ||
            !shop.Player.Runtime.TryGet<StorageCoordinators>(out var devices) || !devices.HasPressedKey()) return false;
        var device = shop.FirstStorageCoordinator(visibleStorageRoots);
        if (device == null) return false;
        bool used = false;
        for (int i=0;i<device.Presets.Count;i++)
        {
            var key = device.Presets[i].Key;
            if (key == KeyCode.None || !Input.GetKeyDown(key)) continue;
            bool first = true;
            for (int j=0;j<i;j++) if (device.Presets[j].Key == key) { first = false; break; }
            if (first) { ToggleStoragePresets(device,key,Input.mousePosition); used = true; }
        }
        return used;
    }

    private readonly List<ShopArea> visibleStorageRoots = new();
    private readonly List<StorageRootVisibility> storageRoots = new();
    private void UnbindStorageRoots()
    {
        foreach (var node in storageRoots)
        {
            if (!node) continue;
            node.Changed = null;
            UnityEngine.Object.Destroy(node);
        }
        storageRoots.Clear(); visibleStorageRoots.Clear();
    }
    private void BindStorageRoots()
    {
        // REV13 initially shows its fixed inventory windows in this order. Reopened windows go last.
        foreach (var area in new[] { ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.Dossier, ShopArea.Trash,
                 ShopArea.Storage, ShopArea.Counter, ShopArea.HiddenStash, ShopArea.CassetteDeck, ShopArea.CassetteStorage, ShopArea.Facilities })
        {
            var view = GetView(area);
            if (view == null) continue;
            // The counter-top fixture itself exposes its inventory even while its contents window is closed.
            var root = view.Fixture ? view.Fixture.gameObject : view.Root.gameObject;
            var listener = root.AddComponent<StorageRootVisibility>();
            storageRoots.Add(listener);
            listener.Changed = visible =>
            {
                if (visible) visibleStorageRoots.Add(area); else visibleStorageRoots.Remove(area);
            };
            if (root.activeInHierarchy) visibleStorageRoots.Add(area);
        }
    }

    internal void ToggleStoragePresets(IStorageCoordinator coordinator,KeyCode key,Vector2 point)
    {
        if (key == KeyCode.None) return;
        var links = new List<(ShopWindowTarget Target, StorageBinding Binding, bool Open)>();
        var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        bool open = false;
        foreach (var preset in coordinator.Presets)
        {
            if (preset.Key != key) continue;
            foreach (var binding in preset.Items)
            {
                var item = binding.Item;
                if (item == null || !seen.Add(item) || !StorageCoordinator.HasContentWindow(item)) continue;
                var target = shop.StorageWindowTarget(binding);
                if (target == null || !shop.Get<ShopItemActions>().CanOpenWindow(target)) continue;
                bool showing = openInventories.ContainsKey(item) || customWindows.ContainsKey(item) ||
                    componentWindows.ContainsKey(item) || readingTarget?.Item == item;
                links.Add((target,binding,showing)); open |= !showing;
            }
        }
        if (!open)
        {
            foreach (var link in links)
            {
                if (openInventories.ContainsKey(link.Target.Item)) CloseInventory(link.Target.Item,playSound:false);
                else ToggleItemWindow(link.Target,null,null);
            }
            if (links.Count > 0 && links[0].Target.Item.TryGet<Gameplay.IItemInteractionSounds>(out var sounds) &&
                (sounds.Close ?? sounds.Open) is { } sound) PlayItemEffect(sound);
            return;
        }
        int offset = 0;
        foreach (var link in links)
        {
            if (link.Open) continue;
            var position = point + new Vector2(24,-24) * offset;
            if (!PresentItemWindow(link.Target,placement:WindowPlacement.AtScreenPoint(position),screenPoint:position)) continue;
            offset++;
            if (link.Binding.Tabs.Count == 0) continue;
            if (link.Target.Item.TryGet<IItemContentTabs>(out var model))
            {
                for (int i=0;i<model.GroupCount && i<link.Binding.Tabs.Count;i++) model.Select(i,link.Binding.Tabs[i]);
                continue;
            }
            if (StorageSurface(link.Target.Item) is not { } surface) continue;
            var tabs = surface.GetComponentsInChildren<WindowTabSelection>(true);
            for (int i=0;i<tabs.Length && i<link.Binding.Tabs.Count;i++) tabs[i].Select(link.Binding.Tabs[i]);
        }
    }
}


internal sealed class StorageRootVisibility : MonoBehaviour
{
    internal Action<bool> Changed;
    private void OnEnable() => Changed?.Invoke(true);
    private void OnDisable() => Changed?.Invoke(false);
}
