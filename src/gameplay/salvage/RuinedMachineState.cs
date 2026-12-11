using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Salvage;

/// <summary>Core state controller for a Ruined Machine instance: lazy layout population, reveal flow, tampering, dismantling, and auto-stripping.</summary>
public class RuinedMachineState : ItemComponent, IRuinedMachine, IRuinedMachineLayoutInspection, IItemUnitValue, IItemSpriteVariant, IRenderState, IItemInfoProvider, ISalvageTarget, IItemStateComponent
{
    public const string ComponentStateKey = "ps::component/ruined_machine";
    public const string IntroOpenedFlag = "salvage.ruinedMachineIntroOpened";

    private readonly IItemFactory factory;
    private readonly IItemRegistry registry;
    private readonly PublishedDefinitions<RuinedMachineLayoutDefinition> layouts;
    private int spriteIndex;
    private int introStep;
    private bool populated;
    private bool internalRevealed;
    private bool cacheRevealed;
    private bool tampered;
    private string cacheLockId = "";
    private int tamperGuardDepth;

    public RuinedMachineTierDefinition Tier { get; }
    public int Size => Tier.Size;
    public RuinedMachineTrays Trays { get; }
    public bool IsPopulated => populated;
    public bool IsInternalRevealed => internalRevealed;
    public bool IsCacheRevealed => cacheRevealed;
    public bool IsTampered => tampered;
    public bool IsResolvingTamper => tamperGuardDepth > 0;
    public string CacheLockId
    {
        get => cacheLockId;
        set { cacheLockId = value ?? ""; MarkDataChanged(); }
    }

    public long UnitValue => tampered ? 0 : Tier.BaseValue;
    public ShopSpriteReference Art => new(RuinedMachineLocks.ComponentAtlas, Tier.Sprites[spriteIndex % Tier.Sprites.Count]);
    public event Action Changed;
    public string StateKey => ComponentStateKey;
    public int SchemaVersion => 1;

    public RuinedMachineState(
        RuinedMachineTierDefinition tier,
        RuinedMachineTrays trays,
        IItemFactory factory,
        IItemRegistry registry,
        PublishedDefinitions<RuinedMachineLayoutDefinition> layouts)
    {
        Tier = tier ?? throw new ArgumentNullException(nameof(tier));
        Trays = trays ?? throw new ArgumentNullException(nameof(trays));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        this.layouts = layouts;
        spriteIndex = tier.Sprites.Count > 1 ? GameplayRandom.Current.Next(tier.Sprites.Count) : 0;
        trays.State = this;
    }

    public RuinedMachineLayoutAnalyzer.AnalysisReport AnalyzeLayout(bool isInternal) =>
        new RuinedMachineLayoutReports(factory, registry).Analyze(Trays.Slots, isInternal ? Trays.Internal : Trays.External, Size, isInternal);

    public void EnsurePopulated() => EnsurePopulated(allowIntro: true);

    public void EnsurePopulated(bool allowIntro)
    {
        if (populated || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return;
        if (!allowIntro && introStep == 0) introStep = -1;
        populated = true;
        PopulateSection(RuinedMachineSection.External);
        NotifyChanged();
    }

    public bool RevealInternal()
    {
        if (internalRevealed || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        if (!populated) EnsurePopulated();
        internalRevealed = true;
        PopulateSection(RuinedMachineSection.Internal);
        Trays.RefreshLayout();
        NotifyChanged();
        return true;
    }

    public bool RevealCache()
    {
        if (cacheRevealed || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        cacheRevealed = true;
        int score = 1 + Size + RuinedMachineLocks.GetScore(cacheLockId);
        RuinedMachineGenerator.PopulateCache(Trays, Trays.Cache, score, Size, factory, registry);
        Trays.RefreshLayout();
        NotifyChanged();
        return true;
    }

    public void MarkTampered()
    {
        if (tampered) return;
        tampered = true;
        NotifyChanged();
    }

    public void RunWithoutTamper(Action action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        tamperGuardDepth++;
        try { action(); }
        finally { tamperGuardDepth--; }
    }

    public bool HasUnopenedSection()
    {
        if (!populated || !internalRevealed) return true;
        if (cacheRevealed) return false;
        foreach (var p in Trays.Slots.Contents)
            if (Trays.Internal.ContainsIndex(p.OriginIndex) &&
                RuinedMachineCircuit.IsPart(p.Item, RuinedPartKind.AccessPanel) &&
                !RuinedMachineCircuit.IsRemoved(p.Item))
                return true;
        return false;
    }

    public long GetLeftoverValue()
    {
        long total = 0;
        foreach (var p in Trays.Slots.Contents)
        {
            var item = p.Item;
            if (item == null || item.Lifecycle != ItemLifecycle.Alive) continue;
            if (item.TryGet<IPuzzleGridComponent>(out _)) continue;
            long unit = item.TryGet<IItemUnitValue>(out var valued) ? valued.UnitValue : item.Definition.DefaultUnitValue;
            total += Math.Max(0, unit);
        }
        return total;
    }

    public bool RequiresDismantleConfirmation(out string reasonKey, out long leftoverValue)
    {
        leftoverValue = GetLeftoverValue();
        if (HasUnopenedSection())
        {
            reasonKey = "mech_rm_dismantle_confirm_sealed";
            return true;
        }
        if (leftoverValue > RuinedMachineLocks.DismantleConfirmValue)
        {
            reasonKey = "mech_rm_dismantle_confirm_value";
            return true;
        }
        reasonKey = null;
        return false;
    }

    public bool CanDismantleWith(ResourceId toolId) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive &&
        (toolId.Equals(SalvageContent.Welder) || toolId.Equals(Recycling.RecyclingContent.ScrapCompactorId));

    public bool CanSalvage(ResourceId tool, IGameItem source) =>
        CanDismantleWith(tool) &&
        RuinedMachineCircuit.SharesOwnership(Owner, source) &&
        !RuinedMachineCircuit.IsInside(source, Owner);

    public bool TrySalvage(ResourceId tool, IGameItem source)
    {
        if (!CanSalvage(tool, source) || !TryDismantle(source, out var unplaced)) return false;
        for (int i = 0; i < unplaced.Count; i++)
            if (unplaced[i].Lifecycle == ItemLifecycle.Alive && !unplaced[i].IsHeld())
                unplaced[i].Destroy();
        return true;
    }

    /// <summary>Destroys the machine without detonating hazards and produces (1 + size) * (2 junk, 1 scrap_metal, 1 wire).</summary>
    public bool TryDismantle(IGameItem sourceTool, out List<IGameItem> unplaced)
    {
        unplaced = new List<IGameItem>();
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        if (sourceTool != null && (!RuinedMachineCircuit.SharesOwnership(Owner, sourceTool) || RuinedMachineCircuit.IsInside(sourceTool, Owner)))
            return false;
        var machineGrid = SalvageContent.ShopHolder(Owner) ?? SalvageContent.ShopHolder(sourceTool);
        var overflow = Owner.FindHolder<IItemOverflowDestination>() ?? sourceTool?.FindHolder<IItemOverflowDestination>();
        var possession = Owner.Components.Possession;
        int multiplier = Math.Max(1, 1 + Size);
        var produced = new List<IGameItem>();
        try
        {
            for (int i = 0; i < RuinedMachineLocks.DismantleYield.Length; i++)
            {
                var (id, count) = RuinedMachineLocks.DismantleYield[i];
                var rid = StockItem.Item(id);
                for (int c = 0; c < count * multiplier; c++)
                {
                    var item = factory.Create(rid);
                    ItemPossession.Transfer(item, possession);
                    produced.Add(item);
                }
            }
        }
        catch
        {
            for (int i = 0; i < produced.Count; i++) produced[i].Destroy();
            throw;
        }

        RunWithoutTamper(() => Owner.Destroy());
        var absorber = sourceTool?.TryGet<ISalvageYieldAbsorber>(out var recv) == true ? recv : null;
        var toRestore = new List<IGameItem>();
        for (int i = 0; i < produced.Count; i++)
        {
            var item = produced[i];
            if (absorber != null && absorber.TryAbsorbYield(item)) continue;
            toRestore.Add(item);
        }
        if (machineGrid != null && toRestore.Count > 0)
        {
            if (machineGrid.Session != null) machineGrid.Session.RestoreItems(toRestore);
            else for (int i = 0; i < toRestore.Count; i++) machineGrid.RestoreDetached(toRestore[i]);
            return true;
        }
        for (int i = 0; i < toRestore.Count; i++)
        {
            if (overflow?.TryPlaceOverflow(toRestore[i]) == true) continue;
            unplaced.Add(toRestore[i]);
        }
        return true;
    }

    /// <summary>Cuts the entire orthogonally connected cluster of wire tiles containing <paramref name="wire"/> in one operation (used by wire spooler in U24).</summary>
    public bool OnWireSpoolerUsed(IGameItem wire, IGameItem sourceTool)
    {
        if (!RuinedMachineCircuit.TryFindHost(wire, out var host, out var grid, out _) || !ReferenceEquals(host, this))
            return false;
        if (!RuinedMachineCircuit.IsPart(wire, RuinedPartKind.Wire) || RuinedMachineCircuit.IsRemoved(wire))
            return false;
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        MarkTampered();
        var run = RuinedMachineCircuit.GetWireRun(Trays.Slots, grid, wire);
        var triggered = RuinedMachineCircuit.GetTriggeredAntiTampers(Trays.Slots, grid, wire);
        RunWithoutTamper(() =>
        {
            for (int i = 0; i < run.Count; i++)
                if (run[i].Lifecycle == ItemLifecycle.Alive)
                    run[i].Destroy();
        });
        if (RuinedMachineCircuit.FireAntiTampers(this, Trays.Slots, grid, triggered))
        {
            RuinedMachineCircuit.RefreshHazards(Trays.Slots, grid);
            return true;
        }
        RuinedMachineCircuit.RefreshHazards(Trays.Slots, grid);
        for (int i = 0; i < run.Count; i++)
            if (GameplayRandom.Current.Next(100) < RuinedMachineLayoutParams.WireSalvageChance)
                RuinedMachinePart.DeliverYield(this, sourceTool, factory, StockItem.Item("wire"));
        return true;
    }

    public bool HasPartsLeft() =>
        !populated ? Owner != null && Owner.Lifecycle == ItemLifecycle.Alive : FindNextAutoPart(out _) != null;

    /// <summary>Safely strips one prioritized element from External → revealed Internal → revealed Cache for the automated Deconstructor (U27).</summary>
    public AutoStripStep StripNextPart()
    {
        if (!populated) EnsurePopulated(allowIntro: false);
        var part = FindNextAutoPart(out var section);
        if (part == null) return null;
        MarkTampered();
        var step = new AutoStripStep();
        RunWithoutTamper(() =>
        {
            if (!part.TryGet<IPuzzleGridComponent>(out var comp))
            {
                if (Trays.TryExtractForAutoStrip(part))
                    step.Loot = part;
                return;
            }
            switch (comp.Kind)
            {
                case RuinedPartKind.Screw:
                    comp.MarkRemoved();
                    step.YieldId = StockItem.Item("nuts_metal");
                    step.YieldChance = RuinedMachineLayoutParams.ScrewMetalScrewChance;
                    break;
                case RuinedPartKind.StructuralPanel:
                    part.Destroy();
                    step.YieldId = StockItem.Item("scrap_metal");
                    step.YieldChance = 100f;
                    break;
                case RuinedPartKind.Wire:
                    part.Destroy();
                    step.YieldId = StockItem.Item("wire");
                    step.YieldChance = RuinedMachineLayoutParams.WireSalvageChance;
                    break;
                case RuinedPartKind.AntiTamper:
                    part.Destroy();
                    step.YieldId = StockItem.Item("common_electronic");
                    step.YieldChance = 100f;
                    break;
                case RuinedPartKind.CardSwiper:
                    if (part.TryGet<IPuzzleCardSwiper>(out var swiper)) swiper.Unlock();
                    break;
                case RuinedPartKind.AccessPanel:
                    comp.MarkRemoved();
                    step.YieldId = StockItem.Item("scrap_metal");
                    step.YieldChance = 100f;
                    if (section == RuinedMachineSection.External) RevealInternal();
                    else if (section == RuinedMachineSection.Internal) RevealCache();
                    break;
                default:
                    part.Destroy();
                    break;
            }
            if (section != RuinedMachineSection.Cache)
                RuinedMachineCircuit.RefreshHazards(Trays.Slots, Trays.GetGrid(section));
        });
        return step;
    }

    private IGameItem FindNextAutoPart(out RuinedMachineSection bestSection)
    {
        bestSection = RuinedMachineSection.External;
        var sections = new List<RuinedMachineSection> { RuinedMachineSection.External };
        if (internalRevealed) sections.Add(RuinedMachineSection.Internal);
        if (cacheRevealed) sections.Add(RuinedMachineSection.Cache);

        for (int s = 0; s < sections.Count; s++)
        {
            var section = sections[s];
            var grid = Trays.GetGrid(section);
            IGameItem best = null;
            int bestRank = int.MaxValue;
            int bestY = int.MaxValue;
            int bestX = int.MaxValue;
            foreach (var p in Trays.Slots.Contents)
            {
                if (!grid.ContainsIndex(p.OriginIndex)) continue;
                var item = p.Item;
                if (item == null || item.Lifecycle != ItemLifecycle.Alive) continue;
                int rank = GetAutoStripRank(item, section);
                if (rank < 0) continue;
                int offset = p.OriginIndex - grid.Start;
                int x = offset % grid.Width;
                int y = offset / grid.Width;
                if (rank < bestRank || (rank == bestRank && (y < bestY || (y == bestY && x < bestX))))
                {
                    best = item;
                    bestRank = rank;
                    bestY = y;
                    bestX = x;
                }
            }
            if (best != null)
            {
                bestSection = section;
                return best;
            }
        }
        return null;
    }

    private static int GetAutoStripRank(IGameItem item, RuinedMachineSection section)
    {
        if (item.TryGet<IAutoStrippablePart>(out var custom))
            return custom.GetStripPriority(section);
        if (!item.TryGet<IPuzzleGridComponent>(out var comp))
            return 5;
        if (comp.IsRemoved || comp.Kind == RuinedPartKind.ReinforcedPanel) return -1;
        return comp.Kind switch
        {
            RuinedPartKind.Screw => 0,
            RuinedPartKind.StructuralPanel => 1,
            RuinedPartKind.Wire => 2,
            RuinedPartKind.AntiTamper => 3,
            RuinedPartKind.CardSwiper => RuinedMachineCircuit.IsLockedSwiper(item) ? 4 : -1,
            RuinedPartKind.AccessPanel => 7,
            _ => 6
        };
    }

    private void PopulateSection(RuinedMachineSection section)
    {
        bool isInternal = section == RuinedMachineSection.Internal;
        var grid = Trays.GetGrid(section);
        RuinedMachineLayoutDefinition chosen = null;
        if (layouts != null)
        {
            int step = ClaimIntroStep(isInternal);
            if (step > 0)
            {
                var introLayout = RuinedMachineLayoutLoader.FindIntro(layouts, step, isInternal);
                if (introLayout != null && RuinedMachineLayoutLoader.IsBuildable(introLayout, factory, registry))
                    chosen = introLayout;
            }
            if (chosen == null && RuinedMachineGenerator.Roll(20))
                chosen = RuinedMachineLayoutLoader.PickRandom(layouts, Size, isInternal, factory, registry);
        }
        if (chosen != null)
        {
            RuinedMachineLayoutLoader.Apply(Trays, grid, chosen, Size, factory, registry,
                resolve: true, seal: true, onCacheLockAssigned: id => cacheLockId = id);
            return;
        }
        if (isInternal)
            RuinedMachineGenerator.PopulateInternalGrid(Trays, grid, Tier.LayoutParams, factory, registry, id => cacheLockId = id);
        else
            RuinedMachineGenerator.PopulateExternalGrid(Trays, grid, Tier.LayoutParams, factory, registry);
    }

    private int ClaimIntroStep(bool isInternal)
    {
        if (introStep != 0) return introStep;
        if (isInternal || Size != 0 || layouts == null) return 0;
        var shop = SalvageContent.ShopHolder(Owner)?.Session;
        if (shop == null) return 0;
        int maxIntro = RuinedMachineLayoutLoader.IntroStepCount(layouts);
        if (maxIntro <= 0) return 0;
        var flags = shop.Player.Get<StoryFlags>();
        int next = flags.Get<int>(IntroOpenedFlag) + 1;
        if (next > maxIntro) return 0;
        flags.Set(IntroOpenedFlag, next);
        introStep = next;
        return next;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        if (!internalRevealed)
            output.Add(new ItemInfoEntry(RuinedMachinePart.FormatMechanic(shop, "mech_rm_internal_sealed",
                "The internal section is sealed behind an access panel.")));
        string welderName = shop?.Texts.ForSource(ResourceId.VanillaSource).Bind(SalvageContent.Welder, "name").Value;
        if (string.IsNullOrEmpty(welderName)) welderName = "Welder";
        output.Add(new ItemInfoEntry(RuinedMachinePart.FormatMechanic(shop, "mech_rm_dismantle_hint",
            "You can dismantle it with a {0} for scrap. Anything left inside will be destroyed.", welderName)));
    }

    private void NotifyChanged()
    {
        MarkDataChanged();
        Changed?.Invoke();
    }

    public JObject SaveData()
    {
        var data = new JObject();
        if (spriteIndex != 0) data["sprite"] = spriteIndex;
        if (populated) data["populated"] = true;
        if (internalRevealed) data["internalRevealed"] = true;
        if (cacheRevealed) data["cacheRevealed"] = true;
        if (tampered) data["tampered"] = true;
        if (introStep != 0) data["introStep"] = introStep;
        if (!string.IsNullOrEmpty(cacheLockId)) data["cacheLock"] = cacheLockId;
        return data;
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unsupported ruined machine schema version.");
        spriteIndex = Math.Max(0, data?.Value<int>("sprite") ?? 0);
        populated = data?.Value<bool>("populated") == true;
        internalRevealed = data?.Value<bool>("internalRevealed") == true;
        cacheRevealed = data?.Value<bool>("cacheRevealed") == true;
        tampered = data?.Value<bool>("tampered") == true;
        introStep = data?.Value<int>("introStep") ?? 0;
        cacheLockId = data?.Value<string>("cacheLock") ?? "";
        Trays.RefreshLayout();
        NotifyChanged();
    }
}
