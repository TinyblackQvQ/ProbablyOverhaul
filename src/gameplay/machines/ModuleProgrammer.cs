using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>Module Programmer workstation supporting charge banking, affix rewriting via <see cref="IModuleAffixes"/>, and consuming empty standard units to upgrade hypertech units.</summary>
public class ModuleProgrammer : Workstation, IModuleProgrammer, IItemDropTarget, IItemDropSource,
    IMachinePowerDraw, IRechargeableMachine, IItemProcessor, ISocketStorage,
    IItemPanelCommands, IItemPanelCommandRevision, IItemInfoProvider
{
    public const int BatterySlot = 0;
    public const int ModuleSlot = 1;
    public static readonly ResourceId TurboSound = new(ResourceId.VanillaSource, "sound", "turbo");

    private readonly ModuleProgrammerDefinition config;
    private readonly IReadOnlyDictionary<ResourceId, ModuleAffixDefinition> affixCatalog;
    private readonly ModuleProgrammerTexts texts;
    private readonly IWritableBaseProperty<int> nightlyRate;
    private int energy;
    private int upgradeRateBonus;

    public ItemDropHandlers OnDropItem { get; }
    public bool IsHypertech => config.IsHypertech;
    public int Energy => energy;
    public int MaxEnergy => config.MaxEnergy;
    public int RewriteCost => Math.Max(1, config.RewriteCost);
    public int Charges => energy / RewriteCost;
    public int MaxCharges => config.IsHypertech ? int.MaxValue : config.MaxCharges;
    public bool IsReady => Charges >= 1;
    public IModifiableProperty<int> NightlyRate => nightlyRate;
    public int PowerDraw => Math.Max(1, nightlyRate.Value);
    public int HypertechLevel => config.IsHypertech
        ? 1 + Math.Max(0, PowerDraw - config.BaseNightlyRate) / Math.Max(1, config.UpgradeRateIncrement)
        : 1;
    public IGameItem InstalledModule => GetSlot(ModuleSlot).Item;
    public event Action<IGameItem, ResourceId?, ResourceId> TraitRewritten;

    public ModuleProgrammer(
        MachineDefinition machineDef,
        ModuleProgrammerDefinition config,
        IItemFactory factory,
        IReadOnlyDictionary<ResourceId, ModuleAffixDefinition> affixCatalog,
        ModuleProgrammerTexts texts)
        : base(machineDef, factory, 2, (item, slot) => slot == BatterySlot
            ? item.TryGet<IItemPower>(out _)
            : slot == ModuleSlot && config.CanProgramModule.Value(item), null, Array.Empty<SlotGrid>(), observeContents: true)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.affixCatalog = affixCatalog ?? throw new ArgumentNullException(nameof(affixCatalog));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        nightlyRate = new ModifiableProperty<int>(Math.Max(1, config.BaseNightlyRate), static (a, b) => checked(a + b));
        OnDropItem = new ItemDropHandlers(this, TryAbsorbStandard, CanAbsorbStandard);
    }

    public bool IsSocketSlot(int slot) => slot is BatterySlot or ModuleSlot;
    protected override bool IsModuleSocket(int index) => index == ModuleSlot;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(BatterySlot).Item, amount);
    public bool CanProgram(IGameItem module) => config.CanProgramModule.Value(module);

    public IReadOnlyList<ResourceId> GetRewriteCandidates(int slotIndex)
    {
        var result = new List<ResourceId>();
        if ((uint)slotIndex >= (uint)config.MaxTraitSlots) return result;
        var module = InstalledModule;
        if (module == null || !CanProgram(module) || !module.TryGet<IModuleAffixes>(out var affixes)) return result;

        bool isNode = module.TryGet<IModuleNode>(out _);
        ResourceId? currentId = slotIndex < affixes.Count ? affixes.GetAffix(slotIndex).Id : null;
        if (currentId is { } existing && !affixes.CanRemoveAffix(existing)) return result;

        var siblings = new List<ModuleAffixDefinition>();
        for (int i = 0; i < affixes.Count; i++)
            if (i != slotIndex) siblings.Add(affixes.GetAffix(i));

        foreach (var candidate in affixCatalog.Values)
        {
            if (!candidate.IsReversible) continue;
            if (candidate.Target == ModuleAffixTarget.Module && isNode) continue;
            if (candidate.Target == ModuleAffixTarget.Node && !isNode) continue;
            if (currentId?.Equals(candidate.Id) == true) continue;
            bool conflicts = false;
            for (int i = 0; i < siblings.Count; i++)
            {
                var sib = siblings[i];
                if (sib.Id.Equals(candidate.Id) || Conflicts(candidate, sib.Id) || Conflicts(sib, candidate.Id))
                {
                    conflicts = true;
                    break;
                }
            }
            if (!conflicts) result.Add(candidate.Id);
        }
        return result;
    }

    private static bool Conflicts(ModuleAffixDefinition def, ResourceId otherId)
    {
        if (def.Excludes == null) return false;
        for (int i = 0; i < def.Excludes.Count; i++)
            if (def.Excludes[i].Equals(otherId)) return true;
        return false;
    }

    public bool CanRewrite(int slotIndex) => GetRewriteCandidates(slotIndex).Count > 0;

    public bool TryRewrite(int slotIndex, Random random = null)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!IsReady || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        var module = InstalledModule;
        if (module == null || !module.TryGet<IModuleAffixes>(out var affixes)) return false;
        var candidates = GetRewriteCandidates(slotIndex);
        if (candidates.Count == 0) return false;
        var chosen = config.PickReplacementAffix.Value(module, slotIndex, candidates, random ?? GameplayRandom.Current);
        ResourceId? previous = slotIndex < affixes.Count ? affixes.GetAffix(slotIndex).Id : null;
        bool ok = previous is { } prevId
            ? affixes.TryReplaceAffix(prevId, chosen)
            : affixes.TryAddAffix(chosen);
        if (!ok) return false;
        energy = Math.Max(0, energy - RewriteCost);
        ItemSound.Play(Owner, TurboSound);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        TraitRewritten?.Invoke(module, previous, chosen);
        return true;
    }

    public bool CanAbsorbStandard(IGameItem standardProgrammer)
    {
        if (!config.IsHypertech || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        long nextBonus = (long)upgradeRateBonus + Math.Max(1, config.UpgradeRateIncrement);
        if (nextBonus > int.MaxValue || config.BaseNightlyRate + nextBonus > int.MaxValue) return false;
        if (standardProgrammer == null || standardProgrammer.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(standardProgrammer, Owner))
            return false;
        if (Owner.Components.Possession?.Owner is not Player player || !ReferenceEquals(standardProgrammer.Components.Possession?.Owner, player))
            return false;
        if (!standardProgrammer.TryGet<IModuleProgrammer>(out var other) || other.IsHypertech) return false;
        // Upstream 101-rev2 ModuleProgrammerHelper.CanUpgradeHypertech: standard programmer must be completely empty.
        return standardProgrammer.Components.Contents == null || !standardProgrammer.Components.Contents.PhysicalChildren.Any();
    }

    public bool TryAbsorbStandard(IGameItem standardProgrammer)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanAbsorbStandard(standardProgrammer)) return false;
        upgradeRateBonus = checked(upgradeRateBonus + Math.Max(1, config.UpgradeRateIncrement));
        nightlyRate.SetBase(checked(config.BaseNightlyRate + upgradeRateBonus));
        ItemSound.Play(Owner, TurboSound);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        standardProgrammer.Destroy();
        return true;
    }

    public bool CanUseOn(IGameItem target) =>
        !config.IsHypertech && Owner != null && target != null &&
        target.TryGet<IModuleProgrammer>(out var hyper) && hyper.CanAbsorbStandard(Owner);

    public bool TryUseOn(IGameItem target) =>
        !config.IsHypertech && Owner != null && target != null &&
        target.TryGet<IModuleProgrammer>(out var hyper) && hyper.TryAbsorbStandard(Owner);

    public bool UseOnDrop(IGameItem target, ItemDropPhase phase) =>
        phase == ItemDropPhase.Preview ? CanUseOn(target) : TryUseOn(target);

    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (!config.IsHypertech && energy >= MaxEnergy) return false;
        var battery = GetSlot(BatterySlot).Item;
        int draw = PowerDraw;
        if (battery == null || !battery.TryGet<IItemPower>(out var power) || !power.TrySupply(draw))
            return false;
        energy = (int)Math.Min(MaxEnergy, (long)energy + draw);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        return true;
    }

    public string FormatTraitLine(int slotIndex)
    {
        string prefix = slotIndex == 0 ? texts.Trait1.Value : texts.Trait2.Value;
        var module = InstalledModule;
        if (module != null && module.TryGet<IModuleAffixes>(out var affixes) && slotIndex < affixes.Count)
        {
            var info = affixes.GetAffix(slotIndex).BuildInfo.Value();
            var capture = new FirstLineWriter();
            info.Write(ItemInfoView.Summary, capture);
            string name = !string.IsNullOrEmpty(capture.FirstText) ? capture.FirstText : affixes.GetAffix(slotIndex).Id.Id;
            return $"{prefix}: {name}";
        }
        return $"{prefix}: {texts.TraitNone.Value}";
    }

    public string FormatChargeSummary() => config.IsHypertech
        ? texts.ChargesStored.Format(Charges)
        : texts.ChargeFraction.Format(Charges, MaxCharges);

    public string FormatRateSummary() => texts.ChargesPerNight.Format(PowerDraw / RewriteCost);

    public int CommandRevision => (Owner?.Components.InformationVersion ?? 0) ^ ((InstalledModule?.Components.InformationVersion ?? 0) * 397);
    public string TitleKey => "mech_blender_label_control";
    public int Count => config.MaxTraitSlots;
    public string Label(int index) => index == 0 ? texts.Rewrite1.Value : texts.Rewrite2.Value;
    public string LabelKey(int index) => index == 0 ? "mech_module_programmer_btn_rewrite_1" : "mech_module_programmer_btn_rewrite_2";
    public bool CanExecute(int index) => IsReady && CanRewrite(index);
    public bool Execute(int index) => TryRewrite(index);

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        string statusWord = IsReady ? texts.StatusReady.Value : texts.StatusRecharging.Value;
        output.Add(new ItemInfoEntry(texts.Status.Format(statusWord), null,
            IsReady ? Presentation.ItemHintStyle.Complete : Presentation.ItemHintStyle.Warning));
        if (config.IsHypertech)
        {
            output.Add(new ItemInfoEntry(texts.ChargesStored.Format(Charges), null, Presentation.ItemHintStyle.Complete));
            output.Add(new ItemInfoEntry(FormatRateSummary(), null, Presentation.ItemHintStyle.Complete));
            output.Add(new ItemInfoEntry(texts.HypertechHint.Value, null, Presentation.ItemHintStyle.Muted));
        }
        else
        {
            float ratio = MaxEnergy > 0 ? Math.Clamp((float)energy / MaxEnergy, 0f, 1f) : 0f;
            int filled = (int)Math.Round(ratio * 10f);
            string bar = $"[{new string('#', filled)}{new string('-', 10 - filled)}] {texts.Progress.Format(Charges, MaxCharges)}";
            output.Add(new ItemInfoEntry(bar, null, Presentation.ItemHintStyle.Complete));
        }
    }

    public override string StateKey => "ps::component/module_programmer";
    public override int SchemaVersion => 1;

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["energy"] = energy;
        if (config.IsHypertech) data["rate"] = checked(config.BaseNightlyRate + upgradeRateBonus);
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1) throw new ArgumentException("Invalid module programmer schema version.");
        int nextEnergy = ReadNonNegative(data, "energy", MaxEnergy);
        int nextBonus = 0;
        if (config.IsHypertech && data?["rate"] is { } rateToken && rateToken.Type != JTokenType.Null)
        {
            if (rateToken.Type != JTokenType.Integer) throw new ArgumentException("Invalid module programmer rate.");
            int savedRate = (int)rateToken;
            if (savedRate < 0) throw new ArgumentException("Module programmer rate cannot be negative.");
            nextBonus = savedRate > config.BaseNightlyRate ? savedRate - config.BaseNightlyRate : 0;
        }
        base.ReadData(data, version, operation);
        energy = nextEnergy;
        upgradeRateBonus = nextBonus;
        nightlyRate.SetBase(checked(config.BaseNightlyRate + upgradeRateBonus));
    }

    private sealed class FirstLineWriter : IItemInfoWriter
    {
        public string FirstText { get; private set; }
        public void Add(ItemInfoEntry entry) => FirstText ??= entry.Text;
    }

    private static int ReadNonNegative(JObject data, string key, int max)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return 0;
        if (token.Type != JTokenType.Integer) throw new ArgumentException($"Invalid module programmer field '{key}'.");
        int value = (int)token;
        if (value < 0 || value > max) throw new ArgumentException($"Module programmer field '{key}' out of range.");
        return value;
    }
}

/// <summary>Cached localization bindings for <see cref="ModuleProgrammer"/>.</summary>
public class ModuleProgrammerTexts
{
    public TextRef Rewrite1 { get; }
    public TextRef Rewrite2 { get; }
    public TextRef ChargeFraction { get; }
    public TextRef ChargesPerNight { get; }
    public TextRef ChargesStored { get; }
    public TextRef HypertechHint { get; }
    public TextRef Trait1 { get; }
    public TextRef Trait2 { get; }
    public TextRef TraitNone { get; }
    public TextRef Status { get; }
    public TextRef StatusReady { get; }
    public TextRef StatusRecharging { get; }
    public TextRef Progress { get; }

    public ModuleProgrammerTexts(TextCatalog texts, ResourceId itemId)
    {
        Rewrite1 = texts.Bind(itemId, "btn_rewrite_1", "Rewrite Module Trait 1");
        Rewrite2 = texts.Bind(itemId, "btn_rewrite_2", "Rewrite Module Trait 2");
        ChargeFraction = texts.Bind(itemId, "charge", "Charges: {0}/{1}");
        ChargesPerNight = texts.Bind(itemId, "charges_per_night", "Charges per Night: {0}");
        ChargesStored = texts.Bind(itemId, "charges_stored", "Charges: {0}");
        HypertechHint = texts.Bind(itemId, "hypertech_hint", "Use a Module Programmer on it to permanently gain one more charge per night, at a higher power draw.");
        Trait1 = texts.Bind(itemId, "trait_1", "Trait 1");
        Trait2 = texts.Bind(itemId, "trait_2", "Trait 2");
        TraitNone = texts.Bind(itemId, "trait_none", "None");
        Status = texts.Bind(itemId, "status", "Status: {0}");
        StatusReady = texts.Bind(itemId, "status_ready", "Ready");
        StatusRecharging = texts.Bind(itemId, "status_recharging", "Charging");
        Progress = texts.Bind(itemId, "progress", "({0}/{1})");
    }
}
