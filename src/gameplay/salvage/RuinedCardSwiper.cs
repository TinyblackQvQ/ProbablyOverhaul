using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Keycard-locked swipe panel that freezes adjacent puzzle components until opened with a matching or command keycard.</summary>
public class RuinedCardSwiper : RuinedMachinePart, IPuzzleCardSwiper
{
    public const string SwiperStateKey = "ps::component/ruined_card_swiper";
    private static readonly ShopSpriteReference LockedArt = new(RuinedMachineLocks.ComponentAtlas, "rm_card_swiper_lock");
    private static readonly ShopSpriteReference OpenArt = new(RuinedMachineLocks.ComponentAtlas, "rm_card_swiper");

    private string lockId = RuinedMachineLocks.Engineering;
    private bool locked = true;
    private ItemDropHandlers dropHandlers;

    public string LockId => lockId;
    public CrateLockType LockType => RuinedMachineLocks.ToLockType(lockId);
    public bool IsLocked => locked;
    public override string StateKey => SwiperStateKey;
    public override ShopSpriteReference Art => locked ? LockedArt : OpenArt;

    public RuinedCardSwiper(IItemFactory factory, string initialLockId = RuinedMachineLocks.Engineering)
        : base(RuinedPartKind.CardSwiper, factory, "rm_card_swiper_lock", "rm_card_swiper")
    {
        if (!string.IsNullOrEmpty(initialLockId)) lockId = initialLockId;
    }

    public void SetLock(string newLockId)
    {
        lockId = string.IsNullOrEmpty(newLockId) ? RuinedMachineLocks.Engineering : newLockId;
        NotifyVisualAndDataChanged();
    }

    public void Unlock() => UnlockInternal(null);

    private void UnlockInternal(IGameItem spentCard)
    {
        if (!locked || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return;
        locked = false;
        if (RuinedMachineCircuit.TryFindHost(Owner, out var machine, out _, out _))
            machine.MarkTampered();
        try { spentCard?.Destroy(); }
        finally { NotifyVisualAndDataChanged(); }
    }

    private ItemDropResult TrySwipe(IGameItem dropped, ItemDropPhase phase)
    {
        if (!locked || dropped == null || !dropped.TryGet<ICrateKeycard>(out var card))
            return ItemDropResult.Pass;
        if (!RuinedMachineCircuit.SharesOwnership(Owner, dropped))
            return ItemDropResult.Reject;
        bool matches = card.Access == LockType || card.Access == CrateLockType.Command;
        if (phase == ItemDropPhase.Preview)
            return matches ? ItemDropResult.Accept : ItemDropResult.Reject;
        Owner.Runtime?.RequireMainThread();
        if (!matches) return ItemDropResult.Reject;
        using var handoff = ItemPossession.BeginTransfer();
        UnlockInternal(dropped);
        return ItemDropResult.Accept;
    }

    protected override void OnCreated()
    {
        base.OnCreated();
        if (Owner.TryGet<IItemDropTarget>(out var target))
        {
            dropHandlers = target.OnDropItem;
            dropHandlers.Subscribe(TrySwipe);
        }
    }

    protected override void OnDestroyed()
    {
        dropHandlers?.Unsubscribe(TrySwipe);
        dropHandlers = null;
        base.OnDestroyed();
    }

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        output.Add(new ItemInfoEntry(FormatMechanic(shop,
            locked ? "mech_rm_swiper_locked" : "mech_rm_swiper_open",
            locked ? "LOCKED. Items touching it cannot be moved or activated." : "OPEN. Items touching it move freely.")));
    }

    public override JObject SaveData()
    {
        var data = base.SaveData();
        data["lock"] = lockId;
        data["locked"] = locked;
        return data;
    }

    public override void ReadData(JObject data, int version)
    {
        base.ReadData(data, version);
        string savedLock = data?.Value<string>("lock");
        lockId = string.IsNullOrEmpty(savedLock) ? RuinedMachineLocks.Engineering : savedLock;
        locked = data?["locked"]?.Type != JTokenType.Boolean || (bool)data["locked"];
        NotifyVisualAndDataChanged();
    }
}
