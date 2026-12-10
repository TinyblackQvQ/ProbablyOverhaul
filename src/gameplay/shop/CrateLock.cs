using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A shared access credential. Mods may use additional types for their own cards and crates.</summary>
public class CrateLockType
{
    public string Id { get; }
    public HeldItemEffect SealedCrates { get; } = new();
    public CrateLockType(string id = null) => Id = id;
    public static readonly CrateLockType
        Security = new("LOCK_ID_SEC"),
        Command = new("LOCK_ID_COMMAND"),
        Engineering = new("LOCK_ID_ENG"),
        Medical = new("LOCK_ID_MED"),
        Service = new("LOCK_ID_SER"),
        Supply = new("LOCK_ID_SUP"),
        Science = new("LOCK_ID_SCI");
}

/// <summary>Credential read from the actual item dropped on the crate.</summary>
public interface ICrateKeycard : IItemComponent
{
    CrateLockType Access { get; }
}

public sealed class CrateKeycard : ICrateKeycard, ISharableComponent
{
    public CrateLockType Access { get; }
    public CrateKeycard(CrateLockType access) => Access = access ?? throw new ArgumentNullException(nameof(access));
}

/// <summary>A grid that accepts a matching card through its drop callback and unlocks its own slots.</summary>
public sealed class AccessCardStorage : ItemGridContainer, ILockableStorage
{
    public CrateLockType Type { get; }
    private bool sealedCrate = true;
    // The factory can populate the grid during private initialization.
    public bool IsLocked => sealedCrate && Owner?.Lifecycle != ItemLifecycle.Constructing;
    private readonly ResourceId? openSound, wrongCardSound;
    public event Action<IGameItem> Opened;
    private ItemDropHandlers target;

    public AccessCardStorage(IItemFactory factory, GridContainerDefinition layout,
        CrateLockType type, ResourceId? openSound = null, ResourceId? wrongCardSound = null)
        : base(factory, layout)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
        this.openSound = openSound;
        this.wrongCardSound = wrongCardSound;
    }

    private ItemDropResult TryUnlock(IGameItem item, ItemDropPhase phase)
    {
        if (!IsLocked) return ItemDropResult.Pass;
        var box = Owner;
        if (item.TryGet<Manufacturing.IMultiLockKeycard>(out var multi))
        {
            if (phase == ItemDropPhase.Preview) return multi.CanOpen(Type) ? ItemDropResult.Accept : ItemDropResult.Reject;
            box.Runtime?.RequireMainThread();
            if (!multi.TryConsumeFor(Type, out _))
            {
                if (wrongCardSound is { } deniedMulti) ItemSound.Play(box, deniedMulti);
                return ItemDropResult.Reject;
            }
            using var multiTransfer = ItemPossession.BeginTransfer();
            Unlock(null);
            if (box.Lifecycle == ItemLifecycle.Alive && openSound is { } unlockedSound) ItemSound.Play(box, unlockedSound);
            return ItemDropResult.Accept;
        }
        if (!item.TryGet<ICrateKeycard>(out var key)) return ItemDropResult.Pass;
        bool matches = key.Access == Type || key.Access == CrateLockType.Command;
        if (phase == ItemDropPhase.Preview) return matches ? ItemDropResult.Accept : ItemDropResult.Reject;
        box.Runtime?.RequireMainThread();
        if (!matches)
        {
            if (wrongCardSound is { } denied) ItemSound.Play(box, denied);
            return ItemDropResult.Reject;
        }
        using var transfer = ItemPossession.BeginTransfer();
        Unlock(item);
        if (box.Lifecycle == ItemLifecycle.Alive && openSound is { } sound) ItemSound.Play(box, sound);
        return ItemDropResult.Accept;
    }

    public void Unlock() => Unlock(null);

    private void Unlock(IGameItem spentCard)
    {
        var box = Owner;
        box?.Runtime?.RequireMainThread();
        if (!sealedCrate || box?.Lifecycle != ItemLifecycle.Alive) return;
        sealedCrate = false;
        try { Type.SealedCrates.SetActive(box, false); }
        finally
        {
            try { spentCard?.Destroy(); }
            finally { if (box.Lifecycle == ItemLifecycle.Alive) Opened?.Invoke(box); }
        }
    }

    protected override void OnCreated()
    {
        base.OnCreated();
        target = Owner.Get<IItemDropTarget>().OnDropItem;
        target.Subscribe(TryUnlock);
        Type.SealedCrates.SetActive(Owner, sealedCrate);
    }

    protected override void OnDestroyed()
    {
        target?.Unsubscribe(TryUnlock);
        target = null;
        Opened = null;
        base.OnDestroyed();
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["locked"] = sealedCrate;
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (data?["locked"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid crate lock.");
        base.ReadData(data, version, operation);
        sealedCrate = (bool)data["locked"];
        Type.SealedCrates.SetActive(Owner, sealedCrate);
    }

    public void Assemble(ItemBuilder b)
    {
        b.Add<ILockableStorage>(this);
        b.Add<IItemGridStorage>(this);
        b.Add<IRearrangeableGrid>(this);
        b.Add<IItemPutReceiver>(this);
        b.Add<IItemContents>(this);
        b.Add<Trading.ITradeContents>(this);
        ItemDropTarget.For(b);
    }
}
