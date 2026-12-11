using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Machines;

public enum StoragePickResult { Idle, Unavailable, Duplicate, Available }

public interface IStorageCoordinator : IItemOwnedComponent
{
    IReadOnlyList<StoragePreset> Presets { get; }
    StoragePreset AddPreset(string name);
    void RemovePreset(StoragePreset preset);
    void Rename(StoragePreset preset, string name);
    bool TrySetKey(StoragePreset preset, KeyCode key);
    void RemoveItem(StoragePreset preset, StorageBinding binding);
    bool TryBind(StoragePreset preset, IGameItem item, IReadOnlyList<int> tabs);
}

public sealed class StorageBinding
{
    internal readonly ItemReference Reference;
    public IGameItem Item => Reference?.Target;
    public IReadOnlyList<int> Tabs { get; }
    internal StorageBinding(ItemReference reference, int[] tabs)
    { Reference = reference; Tabs = Array.AsReadOnly(tabs); }
}

public sealed class StoragePreset
{
    internal StorageCoordinator Coordinator;
    internal readonly List<StorageBinding> Bindings = new();
    public IReadOnlyList<StorageBinding> Items { get; }
    public string Name { get; internal set; }
    public KeyCode Key { get; internal set; }
    internal StoragePreset(StorageCoordinator owner, string name)
    { Coordinator = owner; Name = name; Items = Bindings.AsReadOnly(); }
    private static readonly Regex PascalCaseSplit = new("(?<=[a-z])(?=[A-Z0-9])", RegexOptions.Compiled);
    public static string KeyName(KeyCode key, Func<string> noKey)
    {
        if (key == KeyCode.None) return noKey();
        if (key is >= KeyCode.Alpha0 and <= KeyCode.Alpha9) return ((int)(key - KeyCode.Alpha0)).ToString();
        if (key is >= KeyCode.Keypad0 and <= KeyCode.Keypad9) return "Numpad " + (int)(key - KeyCode.Keypad0);
        if (key is >= KeyCode.Mouse3 and <= KeyCode.Mouse6) return "Mouse " + (int)(key - KeyCode.Mouse0 + 1);
        return key switch
        {
            KeyCode.Mouse0 => "Left Click",
            KeyCode.Mouse1 => "Right Click",
            KeyCode.Mouse2 => "Wheel Click",
            KeyCode.Return => "Enter",
            KeyCode.LeftControl => "Left Ctrl",
            KeyCode.RightControl => "Right Ctrl",
            KeyCode.LeftMeta => "Left Cmd",
            KeyCode.RightMeta => "Right Cmd",
            KeyCode.KeypadEnter => "Numpad Enter",
            KeyCode.KeypadPlus => "Numpad +",
            KeyCode.KeypadMinus => "Numpad -",
            KeyCode.KeypadMultiply => "Numpad *",
            KeyCode.KeypadDivide => "Numpad /",
            KeyCode.KeypadPeriod => "Numpad .",
            _ => PascalCaseSplit.Replace(key.ToString(), " ")
        };
    }
    internal static bool CanAssign(KeyCode key, bool developerTools = false, bool production = true) =>
        key > KeyCode.None &&
        (key < KeyCode.Mouse0 || key is >= KeyCode.Mouse3 and <= KeyCode.Mouse6) &&
        key is not (KeyCode.Escape or KeyCode.Space or KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Tab or
            KeyCode.Delete or KeyCode.O) &&
        (!developerTools || key != KeyCode.F9) &&
        (production || key is not (KeyCode.D or KeyCode.G or KeyCode.H)) &&
        Enum.IsDefined(typeof(KeyCode), key);
}

internal sealed class StorageCoordinators : IComponent
{
    internal readonly List<StorageCoordinator> Mounted = new();
    private readonly List<(KeyCode Key, int Count)> keys = new();
    internal void Adjust(KeyCode key,int change)
    {
        if (key == KeyCode.None) return;
        for (int i=0;i<keys.Count;i++)
        {
            if (keys[i].Key != key) continue;
            int count = keys[i].Count + change;
            if (count == 0) keys.RemoveAt(i); else keys[i] = (key,count);
            return;
        }
        if (change > 0) keys.Add((key,change));
    }
    internal bool HasPressedKey()
    {
        foreach (var key in keys) if (Input.GetKeyDown(key.Key)) return true;
        return false;
    }
}

public sealed class StorageCoordinator : ItemComponent, IStorageCoordinator, IItemDestinationRule, IItemDocumentStateComponent,
    IItemInfoProvider, IItemRuntimeLifecycle
{
    private readonly List<StoragePreset> presets = new();
    private readonly TextRef noPresets, noKey, one, many;
    private long revision = -1;
    private ItemInfoEntry[] hints;
    private StorageCoordinators mounted;
    public static ResourceId TextId { get; } = StockItem.Item("storage_coordinator");
    public IReadOnlyList<StoragePreset> Presets { get; }
    private StorageCoordinator(TextRef empty, TextRef unbound, TextRef singular, TextRef plural)
    { noPresets = empty; noKey = unbound; one = singular; many = plural; Presets = presets.AsReadOnly(); }
    internal static void Register(ItemWriter writer)
    {
        var definition = StockItem.Define(writer,TextId.Id,"Storage Coordinator",400,"Items/items_tool","storage_coordinator",3,3,
            null,"machine","protected_property");
        Attach(writer,definition);
    }
    /// <summary>Install the standard coordinator model, window, placement rule and input handling on a registered item.</summary>
    public static void Attach(ItemWriter writer, ItemDefinition definition)
    {
        var text = writer.Texts.ForSource(TextId.Source);
        var empty = text.Bind(TextId,"no_presets"); var unbound = text.Bind(TextId,"no_key");
        var singular = text.Bind(TextId,"preset_line_one"); var plural = text.Bind(TextId,"preset_line");
        definition.Extend(b =>
        {
            var model = new StorageCoordinator(empty,unbound,singular,plural);
            b.Add<IStorageCoordinator>(model);
            b.Add<IItemDestinationRule>(model);
            b.Add<IItemInfoProvider>(model);
        });
        writer.SetWindowBuilder(definition.Id,Unity.StorageCoordinatorWindow.Bind(text));
    }
    public void OnMount(ItemRuntimeContext context)
    {
        if (!context.TryGet(out mounted)) context.Set(mounted = new StorageCoordinators());
        mounted.Mounted.Add(this);
        foreach (var preset in presets) mounted.Adjust(preset.Key,1);
    }
    public void OnUnmount()
    {
        if (mounted == null) return;
        foreach (var preset in presets) mounted.Adjust(preset.Key,-1);
        mounted.Mounted.Remove(this); mounted = null;
    }
    public bool Allows(ISlotStorageOwner destination)
    {
        while (destination is IItemOwnedComponent nested && nested.Owner != null)
        {
            if (nested.Owner.Categories.Contains(PlayerCarryInventory.BackpackCategory)) return false;
            destination = nested.Owner.ImmediateHolder();
        }
        return true;
    }
    private bool Owns(StoragePreset preset) => preset != null && preset.Coordinator == this;
    private void Mutating() => Owner?.Runtime?.RequireMainThread();
    private void Changed() { hints = null; MarkDataChanged(); }
    public StoragePreset AddPreset(string name)
    {
        Mutating();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Expected a preset name.",nameof(name));
        var preset = new StoragePreset(this,name.Trim());
        presets.Add(preset); Changed(); return preset;
    }
    public void RemovePreset(StoragePreset preset)
    {
        Mutating();
        if (!Owns(preset)) return;
        mounted?.Adjust(preset.Key,-1); presets.Remove(preset); preset.Coordinator = null; Changed();
    }
    public void Rename(StoragePreset preset, string name)
    {
        Mutating();
        if (!Owns(preset) || string.IsNullOrWhiteSpace(name) || preset.Name == name.Trim()) return;
        preset.Name = name.Trim(); Changed();
    }
    public bool TrySetKey(StoragePreset preset, KeyCode key)
    {
        Mutating();
        if (!Owns(preset) || !StoragePreset.CanAssign(key)) return false;
        if (preset.Key != key)
        {
            mounted?.Adjust(preset.Key,-1); mounted?.Adjust(key,1);
            preset.Key = key; Changed();
        }
        return true;
    }
    public void RemoveItem(StoragePreset preset, StorageBinding binding)
    {
        Mutating();
        if (Owns(preset) && preset.Bindings.Remove(binding)) Changed();
    }
    internal static bool HasContentWindow(IGameItem item) => Shop.ItemWindows.CanOpen(item) &&
        (item.Storage != null || item.TryGet<IItemInventoryPanel>(out _) || item.TryGet<IItemWindow>(out var custom) && custom is IItemContentWindow);

    internal StoragePickResult Verdict(StoragePreset preset, IGameItem item)
    {
        if (item == null) return StoragePickResult.Idle;
        if (!Owns(preset) || ReferenceEquals(Owner,item) || !HasContentWindow(item) ||
            Owner.Components.Possession?.Owner is not Player player || !player.HeldItems.Contains(item)) return StoragePickResult.Unavailable;
        for (var cursor=item.ImmediateHolder() as IItemOwnedComponent; cursor?.Owner is { } ancestor; cursor=ancestor.ImmediateHolder() as IItemOwnedComponent)
            if (!player.HeldItems.Contains(ancestor) || ancestor.Storage is ILockableStorage { IsLocked:true }) return StoragePickResult.Unavailable;
        foreach (var binding in preset.Bindings) if (ReferenceEquals(binding.Item,item)) return StoragePickResult.Duplicate;
        return StoragePickResult.Available;
    }
    public bool TryBind(StoragePreset preset, IGameItem item, IReadOnlyList<int> tabs)
    {
        Mutating();
        if (Verdict(preset,item) != StoragePickResult.Available) return false;
        var selected = tabs == null || tabs.Count == 0 ? Array.Empty<int>() : new int[tabs.Count];
        for (int i = 0; i < selected.Length; i++) selected[i] = tabs[i] >= 0 ? tabs[i] : throw new ArgumentOutOfRangeException(nameof(tabs));
        preset.Bindings.Add(new StorageBinding(ItemReference.To(item),selected)); Changed(); return true;
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (hints == null || revision != noPresets.Revision)
        {
            var entries = new ItemInfoEntry[Math.Max(1,presets.Count)];
            if (presets.Count == 0) entries[0] = new ItemInfoEntry(noPresets.Value,null,ItemHintStyle.Muted);
            for (int i = 0; i < presets.Count; i++)
            {
                var preset = presets[i]; string key = StoragePreset.KeyName(preset.Key,() => noKey.Value);
                string value = preset.Items.Count == 1 ? one.Format(preset.Name,key) : many.Format(preset.Name,key,preset.Items.Count);
                entries[i] = new ItemInfoEntry(value,null,ItemHintStyle.Action);
            }
            hints = entries; revision = noPresets.Revision;
        }
        foreach (var entry in hints) output.Add(entry);
    }
    public string StateKey => "probablystolen::component/storage_coordinator";
    public int SchemaVersion => 1;
    public JObject SaveData() => SaveData(null);
    public JObject SaveData(IItemFactory operation)
    {
        var rows = new JArray();
        foreach (var preset in presets)
        {
            var bindings = new JArray();
            foreach (var entry in preset.Bindings)
            {
                var data = new JObject { ["tabs"] = new JArray(entry.Tabs) };
                if (entry.Reference?.Target != null && operation != null) data["item"] = operation.Document.WriteReference(entry.Reference);
                bindings.Add(data);
            }
            rows.Add(new JObject { ["name"] = preset.Name, ["key"] = (int)preset.Key, ["items"] = bindings });
        }
        return new JObject { ["presets"] = rows };
    }
    public void ReadData(JObject data,int version) => ReadData(data,version,null);
    public void ReadData(JObject data,int version,IItemFactory operation)
    {
        if (version != 1 || data?["presets"] is not JArray rows) throw new FormatException("Invalid coordinator presets.");
        var restored = new List<StoragePreset>();
        foreach (var row in rows)
        {
            if (row is not JObject fields || fields["name"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)fields["name"]) ||
                fields["key"]?.Type != JTokenType.Integer || fields["items"] is not JArray entries) throw new FormatException("Invalid storage preset.");
            KeyCode key = (KeyCode)(int)fields["key"];
            if (key != KeyCode.None && !StoragePreset.CanAssign(key)) throw new FormatException("Invalid coordinator key.");
            var preset = new StoragePreset(this,(string)fields["name"]) { Key = key };
            foreach (var entry in entries)
            {
                if (entry is not JObject binding || binding["tabs"] is not JArray savedTabs) throw new FormatException("Invalid coordinator binding.");
                var tabs = new int[savedTabs.Count];
                for (int i=0;i<tabs.Length;i++)
                {
                    if (savedTabs[i].Type != JTokenType.Integer || (tabs[i]=(int)savedTabs[i])<0) throw new FormatException("Invalid tab selection.");
                }
                preset.Bindings.Add(new StorageBinding(operation?.Document.ReadReference(binding["item"]),tabs));
            }
            restored.Add(preset);
        }
        foreach (var previous in presets) { mounted?.Adjust(previous.Key,-1); previous.Coordinator = null; }
        foreach (var preset in restored) mounted?.Adjust(preset.Key,1);
        presets.Clear(); presets.AddRange(restored); Changed();
    }
}
