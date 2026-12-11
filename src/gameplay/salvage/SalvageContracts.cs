using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Functional role of a built-in component placed inside a Ruined Machine puzzle grid.</summary>
public enum RuinedPartKind
{
    Screw,
    AccessPanel,
    CardSwiper,
    Wire,
    StructuralPanel,
    ReinforcedPanel,
    AntiTamper,
    Clamp,
    ReverseClamp
}

/// <summary>Discrete interior sections owned by a Ruined Machine.</summary>
public enum RuinedMachineSection
{
    External = 0,
    Internal = 1,
    Cache = 2
}

/// <summary>Orthogonal neighbor bitmask latched onto wire tiles when adjacent to linkable puzzle components.</summary>
public static class RuinedWireBits
{
    public const int Up = 1;
    public const int Down = 2;
    public const int Left = 4;
    public const int Right = 8;
}

/// <summary>Fixed structural or circuit part residing on a Ruined Machine grid.</summary>
public interface IPuzzleGridComponent : IItemComponent
{
    RuinedPartKind Kind { get; }
    bool IsRemoved { get; }
    int WireLinks { get; }
    void LatchWireLinks(int mask);
    void MarkRemoved();
}

/// <summary>A hatch that a tool can pry from a shared inventory.</summary>
public interface IPryableAccessPanel : IItemComponent
{
    bool CanPryWith(IGameItem tool);
    bool TryPry(IGameItem tool);
}

/// <summary>Tamper hazard connected to a Ruined Machine circuit (such as an anti-tamper device).</summary>
public interface IPuzzleHazard : IItemComponent
{
    bool IsDisarmed { get; }
    bool IsArmed();
    void Disarm();
    /// <summary>Refresh cached armed-state indications after the circuit changes.</summary>
    void RefreshVisual() { }
}

/// <summary>Keycard-locked swipe mechanism pinning adjacent items on a Ruined Machine grid.</summary>
public interface IPuzzleCardSwiper : IItemComponent
{
    string LockId { get; }
    CrateLockType LockType { get; }
    bool IsLocked { get; }
    void SetLock(string lockId);
    void Unlock();
}

/// <summary>Optional priority override for automated stripping (lower values are stripped earlier; negative values are skipped).</summary>
public interface IAutoStrippablePart : IItemComponent
{
    int GetStripPriority(RuinedMachineSection section);
}

/// <summary>Optional receiver implemented by salvage tools (such as material compactors) that absorb scrap yields directly.</summary>
public interface ISalvageYieldAbsorber : IItemComponent
{
    bool TryAbsorbYield(IGameItem item);
}

/// <summary>Outcome of removing one step during automated Ruined Machine stripping.</summary>
public class AutoStripStep
{
    public ResourceId? YieldId { get; set; }
    public float YieldChance { get; set; }
    public IGameItem Loot { get; set; }
}

/// <summary>Runtime state and public control contract for a Ruined Machine instance.</summary>
public interface IRuinedMachine : IItemComponent
{
    RuinedMachineTierDefinition Tier { get; }
    int Size { get; }
    bool IsPopulated { get; }
    bool IsInternalRevealed { get; }
    bool IsCacheRevealed { get; }
    bool IsTampered { get; }
    string CacheLockId { get; set; }
    RuinedMachineTrays Trays { get; }
    event Action Changed;

    void EnsurePopulated();
    bool RevealInternal();
    bool RevealCache();
    void MarkTampered();
    void RunWithoutTamper(Action action);
    bool HasUnopenedSection();
    long GetLeftoverValue();
    bool RequiresDismantleConfirmation(out string reasonKey, out long leftoverValue);
    bool CanDismantleWith(ResourceId toolId);
    bool TryDismantle(IGameItem sourceTool, out List<IGameItem> unplaced);
    bool HasPartsLeft();
    AutoStripStep StripNextPart();
    bool OnWireSpoolerUsed(IGameItem wire, IGameItem sourceTool);
}

/// <summary>Procedural generation parameters for a Ruined Machine size tier.</summary>
public struct RuinedMachineLayoutParams
{
    public int Guards { get; set; }
    public int TrunkMin { get; set; }
    public int TrunkMax { get; set; }
    public int FeedMax { get; set; }
    public int ExternalPlatingMin { get; set; }
    public int ExternalPlatingMax { get; set; }
    public int ExternalModuleChance { get; set; }
    public int PrizeModuleChance { get; set; }
    public int PlatingChance { get; set; }
    public int PlatingMax { get; set; }
    public int ElectronicsMin { get; set; }
    public int ElectronicsMax { get; set; }
    public int SalvageChance { get; set; }
    public int ScrewPairsMax { get; set; }
    public int ChargePercentMin { get; set; }
    public int ChargePercentMax { get; set; }
    public int ExtendedCellChance { get; set; }
    public int CacheWidth { get; set; }
    public int CacheChance { get; set; }
    public int CacheSwiperChance { get; set; }
    public int DoubleFeedChance { get; set; }
    public int PowerBusChance { get; set; }

    public static int ScrewMetalScrewChance => 25;
    public static int WireSalvageChance => 35;

    public static RuinedMachineLayoutParams ForSize(int size) => size switch
    {
        2 => new RuinedMachineLayoutParams
        {
            Guards = 2, TrunkMin = 2, TrunkMax = 4, FeedMax = 4,
            ExternalPlatingMin = 4, ExternalPlatingMax = 6, ExternalModuleChance = 32,
            PrizeModuleChance = 35, PlatingChance = 100, PlatingMax = 3,
            ElectronicsMin = 3, ElectronicsMax = 4, SalvageChance = 33,
            ScrewPairsMax = 5, ChargePercentMin = 50, ChargePercentMax = 75,
            ExtendedCellChance = 100, CacheWidth = 4, CacheChance = 100,
            CacheSwiperChance = 66, DoubleFeedChance = 66, PowerBusChance = 50
        },
        1 => new RuinedMachineLayoutParams
        {
            Guards = 1, TrunkMin = 2, TrunkMax = 4, FeedMax = 4,
            ExternalPlatingMin = 3, ExternalPlatingMax = 5, ExternalModuleChance = 20,
            PrizeModuleChance = 42, PlatingChance = 75, PlatingMax = 2,
            ElectronicsMin = 2, ElectronicsMax = 2, SalvageChance = 33,
            ScrewPairsMax = 4, ChargePercentMin = 33, ChargePercentMax = 66,
            ExtendedCellChance = 50, CacheWidth = 3, CacheChance = 50,
            CacheSwiperChance = 33, DoubleFeedChance = 33, PowerBusChance = 0
        },
        _ => new RuinedMachineLayoutParams
        {
            Guards = 1, TrunkMin = 1, TrunkMax = 3, FeedMax = 3,
            ExternalPlatingMin = 2, ExternalPlatingMax = 4, ExternalModuleChance = 12,
            PrizeModuleChance = 38, PlatingChance = 50, PlatingMax = 2,
            ElectronicsMin = 1, ElectronicsMax = 1, SalvageChance = 16,
            ScrewPairsMax = 3, ChargePercentMin = 5, ChargePercentMax = 25,
            ExtendedCellChance = 0, CacheWidth = 2, CacheChance = 25,
            CacheSwiperChance = 0, DoubleFeedChance = 0, PowerBusChance = 0
        }
    };
}

/// <summary>Data definition describing a size tier of Ruined Machine registered via <see cref="BuiltInFlows.RuinedMachineTiers"/>.</summary>
public class RuinedMachineTierDefinition : FunctionDefinition
{
    public int Size { get; }
    public ResourceId ItemId { get; }
    public int GridWidth { get; }
    public int GridHeight { get; }
    public int CacheWidth { get; }
    public long BaseValue { get; }
    public float FindChance { get; }
    public IReadOnlyList<string> Sprites { get; }
    public ShapeGrid BodyShape { get; }
    public string SizeTextKey { get; }
    public string DefaultSizeLabel { get; }
    public RuinedMachineLayoutParams LayoutParams { get; }

    public RuinedMachineTierDefinition(
        ResourceId id,
        int size,
        ResourceId itemId,
        int gridWidth,
        int gridHeight,
        int cacheWidth,
        long baseValue,
        float findChance,
        ShapeGrid bodyShape,
        IReadOnlyList<string> sprites,
        string sizeTextKey,
        string defaultSizeLabel,
        RuinedMachineLayoutParams? layoutParams = null)
        : base(id)
    {
        if (gridWidth <= 0) throw new ArgumentOutOfRangeException(nameof(gridWidth));
        if (gridHeight <= 0) throw new ArgumentOutOfRangeException(nameof(gridHeight));
        if (cacheWidth <= 0) throw new ArgumentOutOfRangeException(nameof(cacheWidth));
        Size = size;
        ItemId = itemId;
        GridWidth = gridWidth;
        GridHeight = gridHeight;
        CacheWidth = cacheWidth;
        BaseValue = Math.Max(0, baseValue);
        FindChance = Math.Max(0f, findChance);
        BodyShape = bodyShape ?? throw new ArgumentNullException(nameof(bodyShape));
        Sprites = Array.AsReadOnly(new List<string>(sprites ?? throw new ArgumentNullException(nameof(sprites))).ToArray());
        if (Sprites.Count == 0) throw new ArgumentException("At least one sprite is required.", nameof(sprites));
        SizeTextKey = sizeTextKey ?? "mech_rm_size_small";
        DefaultSizeLabel = defaultSizeLabel ?? "Small";
        LayoutParams = layoutParams ?? RuinedMachineLayoutParams.ForSize(size);
    }
}

/// <summary>Single serialized placement entry inside a handcrafted Ruined Machine layout JSON.</summary>
public class RuinedMachineLayoutEntry
{
    private Action check;
    private void RequireEditable() => check?.Invoke();
    internal RuinedMachineLayoutEntry CopyFor(Action validate)
    {
        var copy = (RuinedMachineLayoutEntry)MemberwiseClone();
        copy.check = validate;
        return copy;
    }

    private string id = "";
    public string Id { get => id; set { RequireEditable(); id = value; } }
    private int x;
    public int X { get => x; set { RequireEditable(); x = value; } }
    private int y;
    public int Y { get => y; set { RequireEditable(); y = value; } }
    private int orientation;
    public int Orientation { get => orientation; set { RequireEditable(); orientation = value; } }
    private bool flipped;
    public bool Flipped { get => flipped; set { RequireEditable(); flipped = value; } }
    private string opt = "";
    public string Opt { get => opt; set { RequireEditable(); opt = value; } }
    private string shape = "";
    public string Shape { get => shape; set { RequireEditable(); shape = value; } }
}

/// <summary>Handcrafted section layout registered via <see cref="BuiltInFlows.RuinedMachineLayouts"/>.</summary>
public class RuinedMachineLayoutDefinition : FunctionDefinition
{
    public string LayoutId { get; }
    public int Size { get; }
    public string Section { get; }
    public int Weight { get; }
    public bool Enabled { get; }
    public int Intro { get; }
    public string Note { get; }
    public IReadOnlyList<RuinedMachineLayoutEntry> Items { get; }
    public bool IsInternal => string.Equals(Section, "internal", StringComparison.OrdinalIgnoreCase);

    internal int BuildCheck { get; set; }

    public RuinedMachineLayoutDefinition(
        ResourceId id,
        string layoutId,
        int size,
        string section,
        int weight,
        bool enabled,
        int intro,
        string note,
        IReadOnlyList<RuinedMachineLayoutEntry> items)
        : base(id)
    {
        LayoutId = string.IsNullOrWhiteSpace(layoutId) ? id.Id : layoutId;
        Size = size;
        Section = string.IsNullOrWhiteSpace(section) ? "internal" : section;
        Weight = weight;
        Enabled = enabled;
        Intro = intro;
        Note = note ?? "";
        var placements = new RuinedMachineLayoutEntry[items?.Count ?? 0];
        for (int i = 0; i < placements.Length; i++) placements[i] = items[i]?.CopyFor(RequireEditable);
        Items = Array.AsReadOnly(placements);
    }
}

/// <summary>Shared keycard lock table and weighting rules matching upstream Ruined Machine caches.</summary>
public static class RuinedMachineLocks
{
    public const string Service = "LOCK_ID_SER";
    public const string Engineering = "LOCK_ID_ENG";
    public const string Medical = "LOCK_ID_MED";
    public const string Security = "LOCK_ID_SEC";
    public const string Command = "LOCK_ID_COMMAND";

    public static readonly (string LockId, int Weight)[] CacheLocks =
    {
        (Service, 33),
        (Engineering, 21),
        (Medical, 21),
        (Security, 15),
        (Command, 10)
    };

    public static readonly (string ItemId, int Count)[] DismantleYield =
    {
        ("junk", 2),
        ("scrap_metal", 1),
        ("wire", 1)
    };

    public const long DismantleConfirmValue = 50;
    public const string ComponentAtlas = "Items/items_broken_machine";

    public static int GetScore(string lockId) => lockId switch
    {
        Service => 1,
        Engineering => 2,
        Medical => 2,
        Security => 3,
        Command => 4,
        _ => 0
    };

    public static CrateLockType ToLockType(string lockId) => lockId switch
    {
        Service => CrateLockType.Service,
        Engineering => CrateLockType.Engineering,
        Medical => CrateLockType.Medical,
        Security => CrateLockType.Security,
        Command => CrateLockType.Command,
        _ => CrateLockType.Engineering
    };

    public static string RollLockId(Random random = null)
    {
        random ??= GameplayRandom.Current;
        int total = 0;
        for (int i = 0; i < CacheLocks.Length; i++) total += CacheLocks[i].Weight;
        int roll = random.Next(total);
        for (int i = 0; i < CacheLocks.Length; i++)
        {
            if (roll < CacheLocks[i].Weight) return CacheLocks[i].LockId;
            roll -= CacheLocks[i].Weight;
        }
        return CacheLocks[0].LockId;
    }
}
