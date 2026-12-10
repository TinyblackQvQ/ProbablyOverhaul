using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Liquid capacity contract supporting persisted switching between discrete microlitre presets while empty.</summary>
public interface IToggleableLiquidCapacity : ILiquidCapacity
{
    IReadOnlyList<int> Presets { get; }
    int SelectedIndex { get; }
    int MaximumMicrolitres { get; }
    bool CanToggle { get; }
    event Action<int, int> CapacityChanged;
    bool TrySelectIndex(int index);
    bool TryToggle();
}

/// <summary>Switchable microlitre capacity component matching upstream 101-rev2 PipetteHelper (toggles while owned and empty).</summary>
public class ToggleableLiquidCapacity : ItemComponent, IToggleableLiquidCapacity, IItemContextActions, IItemStateComponent, IItemStateReadComplete
{
    private readonly int[] presets;
    private readonly IReadOnlyList<int> presetsView;
    private int selectedIndex;

    public IReadOnlyList<int> Presets => presetsView;
    public int SelectedIndex => selectedIndex;
    public int MaximumMicrolitres { get; }
    public virtual int Microlitres => presets[selectedIndex];
    public event Action<int, int> CapacityChanged;

    public ToggleableLiquidCapacity(IReadOnlyList<int> presets, int initialIndex = 0)
    {
        if (presets == null || presets.Count == 0)
            throw new ArgumentException("At least one microlitre capacity preset is required.", nameof(presets));
        if ((uint)initialIndex >= (uint)presets.Count)
            throw new ArgumentOutOfRangeException(nameof(initialIndex));
        this.presets = new int[presets.Count];
        int max = 0;
        for (int i = 0; i < presets.Count; i++)
        {
            int value = presets[i];
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(presets), "Capacity preset must be positive.");
            for (int j = 0; j < i; j++)
                if (this.presets[j] == value)
                    throw new ArgumentException("Capacity presets must be distinct.", nameof(presets));
            this.presets[i] = value;
            if (value > max) max = value;
        }
        presetsView = Array.AsReadOnly(this.presets);
        MaximumMicrolitres = max;
        selectedIndex = initialIndex;
    }

    public virtual bool CanToggle =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive &&
        Owner.Components.Possession != null &&
        (!Owner.TryGet<ILiquidContainer>(out var container) || container.Contents.Volume == 0);

    public bool TrySelectIndex(int index)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanToggle || (uint)index >= (uint)presets.Length || presets.Length < 2) return false;
        if (index == selectedIndex) return true;
        int previous = presets[selectedIndex];
        selectedIndex = index;
        int next = presets[selectedIndex];
        ItemSound.Play(Owner, GameAudio.MechanicalClick);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        CapacityChanged?.Invoke(previous, next);
        return true;
    }

    public bool TryToggle() => TrySelectIndex((selectedIndex + 1) % presets.Length);

    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        if (Owner == null || player == null || !ReferenceEquals(Owner.Components.Possession?.Owner, player)) return;
        actions.Add(new ItemContextAction(ItemActionText.Toggle, () => TryToggle(), available: () => CanToggle));
    }

    public string StateKey => "ps::component/toggleable_liquid_capacity";
    public int SchemaVersion => 1;

    public JObject SaveData() => new() { ["microlitres"] = presets[selectedIndex] };

    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["microlitres"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid toggleable liquid capacity state.");
        int saved = (int)data["microlitres"];
        int match = Array.IndexOf(presets, saved);
        if (match < 0)
            throw new ArgumentException($"Unsupported liquid capacity preset: {saved}.");
        selectedIndex = match;
    }

    public void AfterRead()
    {
        if (Owner != null && Owner.TryGet<ILiquidContainer>(out var container) && container.Contents.Volume > Microlitres)
            throw new ArgumentException("Stored liquid exceeds restored toggleable capacity.");
    }
}
