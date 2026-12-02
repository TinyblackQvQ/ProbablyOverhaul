using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

// String keys are case-sensitive in REV13. Only map flags with a corresponding PO membership.
internal sealed class VanillaCategoryTags
{
    private static readonly (string Id, string Key)[] Fields = {
        ("backpack", "BACKPACK_TAG"), ("container", "CONTAINER_TAG"), ("pinned", "PINNED_TAG"),
        ("nestable_device", "NESTABLE_DEVICE_TAG"), ("storable_package", "STORABLE_PACKAGE_TAG"),
        ("protected_property", "IMPORTANT_TAG"), ("cigarette", "CIGARETTE_TAG"),
        ("hazardous_waste", "HAZARDOUS_WASTE_TAG")
    };
    internal static bool HasDefaultMembership(NativeItem item, ItemCategoryDefinition category)
    {
        foreach (var field in Fields)
            if (field.Id == category.Id.Id) return item.IsTag(field.Key);
        return item.IsGameItemType(category.Id.Id.ToUpperInvariant());
    }
    internal static (ItemCategoryDefinition Category, string Key)[] Resolve(CategoryRegistry registry)
    {
        var bindings = new List<(ItemCategoryDefinition, string)>();
        foreach (var field in Fields)
            if (registry.TryGet(new ResourceId(ResourceId.VanillaSource, "category", field.Id), out var category))
                bindings.Add((category, field.Key));
        return bindings.ToArray();
    }

    private struct Slot
    {
        internal TagState Base, Effective;
        internal bool SeparateModifier;
    }
    private readonly (ItemCategoryDefinition Category, string Key)[] fields;
    private readonly Slot[] slots;
    private readonly ItemCategories categories;
    private readonly NativeItem native;
    private TagSystem effectiveStore;
    private int revision = -1;

    internal VanillaCategoryTags((ItemCategoryDefinition Category, string Key)[] fields, ItemCategories categories, NativeItem native)
    {
        this.fields = fields;
        this.categories = categories;
        this.native = native;
        slots = new Slot[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            string key = fields[i].Key;
            native.state.dict.TryGetValue(key, out var raw);
            native.modifiedState.dict.TryGetValue(key, out var effective);
            // A factory-supplied modifier can give an item a different effective flag. Leave that pair native.
            slots[i].SeparateModifier = (raw?.valueEnabled ?? false) != (effective?.valueEnabled ?? false);
        }
        Refresh();
    }

    internal void Refresh(bool force = false)
    {
        if (!force && revision == categories.Revision) return;
        revision = categories.Revision;
        bool rebuilt = !ReferenceEquals(effectiveStore, native.modifiedState);
        effectiveStore = native.modifiedState;
        for (int i = 0; i < fields.Length; i++)
        {
            ref var slot = ref slots[i];
            if (slot.SeparateModifier) continue;
            var (category, key) = fields[i];
            bool enabled = categories.Contains(category);
            // Keep existing objects so native code holding the field still sees PO changes.
            if (slot.Base == null) native.state.dict.TryGetValue(key, out slot.Base);
            if (rebuilt || slot.Effective == null) effectiveStore.dict.TryGetValue(key, out slot.Effective);
            if (enabled && slot.Base == null) slot.Base = native.state.GetTag(key);
            if (enabled && slot.Effective == null) slot.Effective = slot.Base;
            if (slot.Base != null) { native.state.dict[key] = slot.Base; slot.Base.SetEnabled(enabled); }
            if (slot.Effective != null) { native.modifiedState.dict[key] = slot.Effective; slot.Effective.SetEnabled(enabled); }
        }
    }

    internal bool Maps(string key)
    {
        foreach (var field in fields) if (field.Key == key) return true;
        return false;
    }

    // Stage all changes before applying either participant's edits. Raw dictionary replacement and
    // modifier-only writes have no single PO category equivalent.
    internal bool Prepare(out List<(ItemCategoryDefinition Category, bool Enabled)> changes)
    {
        changes = null;
        if (revision != categories.Revision) return false;
        for (int i = 0; i < fields.Length; i++)
        {
            if (slots[i].SeparateModifier) continue;
            var (category, key) = fields[i];
            native.state.dict.TryGetValue(key, out var raw);
            if (slots[i].Base != null && !ReferenceEquals(raw, slots[i].Base)) return false;
            bool enabled = raw?.valueEnabled ?? false;
            if (enabled != categories.Contains(category)) (changes ??= new()).Add((category, enabled));
        }
        return true;
    }

    internal void RestoreSlots()
    {
        for (int i = 0; i < fields.Length; i++)
        {
            var slot = slots[i];
            if (slot.SeparateModifier) continue;
            string key = fields[i].Key;
            Restore(native.state, key, slot.Base);
            Restore(native.modifiedState, key, slot.Effective);
        }
    }

    private static void Restore(TagSystem store, string key, TagState previous)
    {
        if (previous != null) store.dict[key] = previous;
        else if (store.dict.Remove(key, out var added)) added?.Disable();
    }

    internal void Release()
    {
        foreach (var slot in slots) { slot.Base?.Disable(); slot.Effective?.Disable(); }
    }
}
