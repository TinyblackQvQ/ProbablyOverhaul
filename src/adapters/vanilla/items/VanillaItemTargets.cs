using System;
using System.Collections.Generic;
using HarmonyLib;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Supplies a stable native item for the supported REV13 callbacks.</summary>
internal sealed partial class VanillaItemTargets : IDisposable
{
    private readonly Dictionary<IGameItem, Target> targets = new();
    private const string PatchId = "tinyblack.probablyoverhaul.liquid-tag-reads";
    private Harmony patch;
    private ChemicalCatalog catalog;
    private ItemPossession playerItems;
    private readonly List<(Chemical Chemical, string Key)> parts = new();
    private readonly CategoryRegistry categories;
    private (ItemCategoryDefinition Category, string Key)[] categoryFields;

    internal VanillaItemTargets(CategoryRegistry categories) => this.categories = categories;

    internal void Install()
    {
        if (patch != null) return;
        var hook = new Harmony(PatchId);
        hook.Patch(AccessTools.Method(typeof(TagSystem), nameof(TagSystem.GetTag), new[] { typeof(string) }),
            postfix: new HarmonyMethod(typeof(VanillaItemTargets), nameof(ReadValue)));
        patch = hook;
    }

    internal bool TryGet(IGameItem item, out NativeItem target)
    {
        target = null;
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        item.Runtime?.RequireMainThread();
        if (targets.TryGetValue(item, out var existing))
        {
            if (existing.Native == null) return false;
            existing.ReadContainerStatus();
            target = existing.Native;
            return true;
        }
        item.TryGet<ILiquidContainer>(out var container);
        if (container != null) Install();
        if (container != null && !ReferenceEquals(catalog, container.Contents.Catalog))
        {
            catalog = container.Contents.Catalog;
            parts.Clear();
            for (int i = 0; i < catalog.Count; i++)
            {
                var chemical = catalog.GetAt(i);
                if (chemical.Id.Source == ResourceId.VanillaSource)
                    parts.Add((chemical, "CURRENT_PART_" + chemical.Id.Id.ToUpperInvariant()));
            }
        }
        item.TryGet<IItemTargetTool>(out var source);
        item.TryGet<IItemDropTarget>(out var receiver);
        var tool = source as VanillaTargetTool ?? receiver as VanillaTargetTool;
        var shell = tool == null ? new VanillaGameItem(item, Remove) : null;
        var view = new Target(item, container, parts, shell);
        targets.Add(item, view);
        item.Destroyed += Remove;
        try
        {
            view.ObserveOwner(playerItems);
            if (tool != null)
            {
                var native = tool.Factory();
                if (item.Lifecycle != ItemLifecycle.Alive || !targets.TryGetValue(item, out var current) || current != view)
                { native?.Destroy(); return false; }
                view.Link(native);
            }
            view.BindCategories(categoryFields ??= VanillaCategoryTags.Resolve(categories));
            if (tool != null) view.BindPrivateState(tool);
        }
        catch { Remove(item); throw; }
        target = view.Native;
        return true;
    }

    // GetTagReadonly uses this same GetTag and then clones the result. Preserve both native return contracts.
    private static void ReadValue(TagSystem __instance, string __0, TagState __result)
    {
        if (__result is BoundValue binding) binding.Read();
        else if (__instance is LinkedTags store && store.Values.TryGetValue(__0, out var linked)) linked.Read();
    }

    private void Remove(IGameItem item)
    {
        item.Destroyed -= Remove;
        if (targets.Remove(item, out var view)) view.Release();
    }

    internal void SetPlayerItems(ItemPossession possession)
    {
        if (ReferenceEquals(playerItems, possession)) return;
        playerItems = possession;
        foreach (var target in targets.Values) target.ObserveOwner(possession);
    }

    internal void Clear()
    {
        foreach (var entry in targets)
        {
            entry.Key.Destroyed -= Remove;
            entry.Value.Release();
        }
        targets.Clear();
        playerItems = null;
        parts.Clear();
        catalog = null;
    }

    public void Dispose()
    {
        Clear();
        patch?.UnpatchAll(PatchId);
        patch = null;
    }

    private enum ValueKind { Amount, Temperature, Capacity, WineStage, Container, PlayerOwned }
    private sealed class LinkedTags : TagSystem
    {
        internal readonly Dictionary<string, BoundValue> Values;
        internal LinkedTags(TagSystem source, Dictionary<string, BoundValue> values) : base(source) => Values = values;
    }
    private sealed class BoundValue : TagState
    {
        private Target target;
        private Chemical chemical;
        private readonly ValueKind kind;
        private TagState nativeBase, nativeEffective;
        internal BoundValue(string key, Target target, ValueKind kind, Chemical chemical = null)
            : base(key, TagSystem.StringToDisplayString(key))
        {
            this.target = target;
            this.chemical = chemical;
            this.kind = kind;
            Enable();
            Read();
        }

        internal void Read()
        {
            if (target == null || target.Editing) return;
            valueEnabled = true;
            if (kind == ValueKind.Amount)
            {
                var sample = target.Container.Contents;
                var part = Resolve(sample.Catalog);
                valueInt = target.SealedWine || part == null ? 0 : sample.GetAmount(part);
            }
            else if (kind == ValueKind.Temperature) valueDouble = target.Container.Contents.Temperature;
            else if (kind == ValueKind.WineStage) valueInt = (int)target.Wine.Stage;
            else if (kind == ValueKind.Container) valueEnabled = target.Capacity?.Microlitres > 0 && !target.SealedWine;
            else if (kind == ValueKind.PlayerOwned) valueEnabled = target.PlayerOwned;
            else valueInt = target.Capacity.Microlitres;
            Publish();
        }

        internal void BindNative(TagState original, TagState effective)
        {
            nativeBase = ReferenceEquals(original, this) ? null : original;
            nativeEffective = ReferenceEquals(effective, this) ? null : effective;
            Publish();
        }

        internal void RestoreSlots(NativeItem native)
        {
            native.state.dict[identifier] = nativeBase ?? this;
            native.modifiedState.dict[identifier] = nativeEffective ?? this;
        }

        private void Publish()
        {
            if (nativeBase != null) CopyValue(nativeBase);
            if (nativeEffective != null && !ReferenceEquals(nativeEffective, nativeBase)) CopyValue(nativeEffective);
        }

        private void CopyValue(TagState slot)
        {
            slot.valueEnabled = valueEnabled;
            if (kind == ValueKind.Temperature) slot.valueDouble = valueDouble;
            else if (kind != ValueKind.Container && kind != ValueKind.PlayerOwned) slot.valueInt = valueInt;
        }

        internal void Release()
        {
            target = null; chemical = null; Destroy(); Publish();
            nativeBase = nativeEffective = null;
        }
        internal Chemical Resolve(ChemicalCatalog catalog) =>
            catalog.Contains(chemical) ? chemical : catalog.TryGet(chemical.Id, out var match) ? match : null;
    }

    // REV13 delegates accept GameItem. The base constructor needs no prefab, renderer or window.
    private sealed class VanillaGameItem : NativeItem
    {
        private IGameItem owner;
        private Action<IGameItem> remove;
        internal VanillaGameItem(IGameItem item, Action<IGameItem> remove)
            : base(item.Definition.Id.Source == ResourceId.VanillaSource ? item.Definition.Id.Id : item.Definition.Id.FullId)
        { owner = item; this.remove = remove; }
        public override void Validate() { }
        public override void Destroy() => remove?.Invoke(owner);
        internal void Detach()
        {
            owner = null;
            remove = null;
            state.Clear();
            modifiedState.Clear();
        }
    }

    private sealed partial class Target
    {
        internal ILiquidContainer Container { get; private set; }
        internal ILiquidCapacity Capacity { get; private set; }
        internal IWineBottle Wine { get; private set; }
        internal bool SealedWine => Wine != null && Wine.Stage != WineStage.Preparing;
        private readonly BoundValue[] amounts = Array.Empty<BoundValue>();
        private readonly BoundValue temperature, capacity, wineStage;
        private readonly BoundValue containerTag, ownedTag;
        internal bool PlayerOwned;
        private IDisposable ownership;
        private IGameItem owner;
        private GameLiquid lastSample;
        private int lastComposition;
        internal VanillaCategoryTags CategoryTags { get; private set; }
        internal VanillaTargetTool Tool { get; private set; }
        internal void BindPrivateState(VanillaTargetTool tool)
        {
            Tool = tool;
            tool.AttachTags(Native, key => nativeValues.ContainsKey(key) || CategoryTags.Maps(key));
        }
        internal bool Alive => owner?.Lifecycle == ItemLifecycle.Alive;
        internal void ApplyCategory(ItemCategoryDefinition category, bool value) => owner.Categories.Set(category, value);

        internal void BindCategories((ItemCategoryDefinition Category, string Key)[] fields) =>
            CategoryTags = new VanillaCategoryTags(fields, owner.Categories, Native);

        internal Target(IGameItem item, ILiquidContainer container, List<(Chemical Chemical, string Key)> parts, VanillaGameItem shell)
        {
            owner = item;
            Native = shell;
            Container = container;
            item.TryGet<ILiquidCapacity>(out var limit);
            Capacity = limit;
            item.TryGet<IWineBottle>(out var wine);
            Wine = wine;
            var baseTags = shell?.state;
            if (shell == null) nativeValues = new Dictionary<string, BoundValue>(StringComparer.Ordinal);
            void Bind(BoundValue value)
            {
                if (baseTags != null) baseTags.dict.Add(value.identifier, value);
                else nativeValues.Add(value.identifier, value);
            }
            ownedTag = new BoundValue("IS_OWNED_TAG", this, ValueKind.PlayerOwned);
            Bind(ownedTag);
            if (container == null)
            {
                if (shell != null) shell.modifiedState = baseTags.Clone();
                owner.Components.InformationChanged += ReadContainerStatus;
                return;
            }
            containerTag = new BoundValue("LIQUID_CONTAINER_TAG", this, ValueKind.Container);
            Bind(containerTag);
            if (baseTags != null && item.TryGet<LiquidDropper>(out _)) baseTags.EnableTag("LIQUID_CONTAINER_DROPPER_TAG");
            if (baseTags != null && item.TryGet<IWaterFilterSocket>(out _)) baseTags.EnableTag("FILTER_CONTAINER_TAG");
            if (wine != null)
            {
                baseTags?.EnableTag("WINE_CONTAINER_TAG");
                wineStage = new BoundValue("WINE_CONTAINER_STATE", this, ValueKind.WineStage);
                Bind(wineStage);
            }
            temperature = new BoundValue("CONTAINER_TEMP_TAG", this, ValueKind.Temperature);
            Bind(temperature);
            if (limit != null)
            {
                capacity = new BoundValue("LIQUID_CONTAINER_CAPACITY", this, ValueKind.Capacity);
                Bind(capacity);
            }
            var sample = container.Contents;
            amounts = new BoundValue[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var value = new BoundValue(part.Key, this, ValueKind.Amount, part.Chemical);
                amounts[i] = value;
                Bind(value);
            }
            if (shell != null) shell.modifiedState = baseTags.Clone();
            lastSample = sample as GameLiquid;
            lastComposition = lastSample?.CompositionVersion ?? 0;
            container.Changed += Changed;
            ReadContainerStatus();
            owner.Components.InformationChanged += ReadContainerStatus;
        }

        internal void ObserveOwner(ItemPossession possession)
        {
            ownership?.Dispose();
            ownership = possession?.Observe(owner, SetOwned);
            if (possession == null) SetOwned(false);
        }

        private void SetOwned(bool owned) { PlayerOwned = owned; ownedTag.Read(); }

        internal void ReadContainerStatus()
        {
            if (Editing) return;
            CategoryTags?.Refresh();
            if (Container == null) return;
            capacity?.Read();
            wineStage?.Read();
            bool enabled = Capacity?.Microlitres > 0 && !SealedWine;
            if (containerTag.IsEnabled() == enabled) return;
            containerTag.Read();
            // REV13 drains the liquid tags and disables the container marker when fermentation starts.
            if (Wine != null) foreach (var value in amounts) value.Read();
        }

        private void Changed(ILiquidContainer container)
        {
            if (Editing) return;
            temperature.Read();
            var sample = container.Contents as GameLiquid;
            if (sample != null && ReferenceEquals(sample, lastSample) && sample.CompositionVersion == lastComposition) return;
            lastSample = sample;
            lastComposition = sample?.CompositionVersion ?? 0;
            foreach (var value in amounts) value.Read();
        }

        internal void Release()
        {
            if (owner == null) return;
            ownership?.Dispose();
            ownership = null;
            ownedTag.Release();
            if (Container != null) Container.Changed -= Changed;
            owner.Components.InformationChanged -= ReadContainerStatus;
            foreach (var value in amounts) value.Release();
            temperature?.Release();
            capacity?.Release();
            wineStage?.Release();
            containerTag?.Release();
            CategoryTags?.Release();
            CategoryTags = null;
            Tool?.DetachTags();
            Tool = null;
            owner = null;
            Container = null;
            Capacity = null;
            Wine = null;
            lastSample = null;
            if (Native is VanillaGameItem shell) shell.Detach();
            else Native?.Destroy();
            Native = null;
        }
    }
}
