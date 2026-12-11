using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Per-registration lookup of lock IDs to card display names and target keycard item mappings.</summary>
public class KeycardLockCatalog
{
    private readonly Dictionary<ResourceId, CrateLockType> byCardId;
    private readonly Dictionary<string, CrateLockType> byLockId;
    private readonly Dictionary<string, TextRef> labelByLockId;
    private readonly IReadOnlyList<string> displayOrder;

    public KeycardLockCatalog(
        Dictionary<ResourceId, CrateLockType> byCardId,
        Dictionary<string, CrateLockType> byLockId,
        Dictionary<string, TextRef> labelByLockId,
        IReadOnlyList<string> displayOrder)
    {
        this.byCardId = byCardId;
        this.byLockId = byLockId;
        this.labelByLockId = labelByLockId;
        this.displayOrder = displayOrder;
    }

    public IReadOnlyList<string> DisplayOrder => displayOrder;
    public bool TryGetLockForCard(ResourceId cardId, out CrateLockType lockType) => byCardId.TryGetValue(cardId, out lockType);
    public bool TryGetLockById(string lockId, out CrateLockType lockType) => byLockId.TryGetValue(lockId, out lockType);
    public string LabelFor(string lockId) => labelByLockId.TryGetValue(lockId, out var text) ? text.Value : lockId;
}

/// <summary>Cached localization bindings for <see cref="HackedKeycard"/>.</summary>
public class HackedKeycardTexts
{
    public TextRef Empty { get; }
    public TextRef Header { get; }
    public TextRef Charge { get; }
    public TextRef StayOn { get; }
    public TextRef StayOff { get; }
    public TextRef StayHint { get; }
    public TextRef Exchange { get; }

    public HackedKeycardTexts(TextCatalog texts, ResourceId itemId)
    {
        Empty = texts.Bind(itemId, "empty", "No access stored");
        Header = texts.Bind(itemId, "header", "Stored access:");
        Charge = texts.Bind(itemId, "charge", "{0}: {1}");
        StayOn = texts.Bind(itemId, "stay_on", "Stays in the Desequencer's input slot");
        StayOff = texts.Bind(itemId, "stay_off", "Moves to the Desequencer's output slot");
        StayHint = texts.Bind(itemId, "stay_hint", "Toggle to switch.");
        Exchange = texts.Bind(itemId, "exchange", "In the trash can, its stored access pays for Underground Exchange deals in place of keycards.");
    }
}

/// <summary>Hacked blank keycard caching disposable keycard authentication charges (upstream 101-rev2 HackedKeycardHelper).</summary>
public class HackedKeycard : ItemComponent, IReservableKeycard, IItemDropTarget, IItemDropSource, IPlayerItemUse, IItemStateComponent, IItemInfoProvider
{
    private readonly Func<KeycardLockCatalog> catalogProvider;
    private readonly HackedKeycardTexts texts;
    private readonly Dictionary<string, int> charges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> reservedCharges = new(StringComparer.Ordinal);
    private bool staysInInput;

    public ItemDropHandlers OnDropItem { get; }
    public IReadOnlyDictionary<string, int> Charges { get; }
    public bool StaysInInput => staysInInput;
    public DialogueText ActionName => ItemActionText.Toggle;
    public event Action Changed;

    public HackedKeycard(Func<KeycardLockCatalog> catalogProvider, HackedKeycardTexts texts)
    {
        this.catalogProvider = catalogProvider ?? throw new ArgumentNullException(nameof(catalogProvider));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        Charges = new ReadOnlyDictionary<string, int>(charges);
        OnDropItem = new ItemDropHandlers(this, TryAbsorb, CanAbsorb);
    }

    private KeycardLockCatalog Catalog => catalogProvider();
    public int GetCharges(CrateLockType lockType) => lockType == null ? 0 : GetCharges(lockType.Id);
    public int GetCharges(string lockId) => !string.IsNullOrEmpty(lockId) && charges.TryGetValue(lockId, out int count)
        ? count - reservedCharges.GetValueOrDefault(lockId) : 0;

    public void SetStaysInInput(bool value)
    {
        Owner?.Runtime?.RequireMainThread();
        if (staysInInput == value) return;
        staysInInput = value;
        MarkDataChanged();
        NotifyChanged();
    }

    public bool CanUse(Player player) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive && player != null && player.HeldItems.Contains(Owner);

    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        SetStaysInInput(!staysInInput);
        ItemSound.Play(Owner, GameAudio.MechanicalClick);
        return true;
    }

    public bool CanOpen(CrateLockType lockType) =>
        lockType != null && (GetCharges(lockType) > 0 || GetCharges(CrateLockType.Command) > 0);

    public bool TryConsumeFor(CrateLockType lockType, out CrateLockType usedType)
    {
        Owner?.Runtime?.RequireMainThread();
        usedType = null;
        if (lockType == null) return false;
        // Upstream 101-rev2 HackedKeycardHelper.PickCharge: prefer exact match before LOCK_ID_COMMAND.
        CrateLockType pick = GetCharges(lockType) > 0 ? lockType : GetCharges(CrateLockType.Command) > 0 ? CrateLockType.Command : null;
        if (pick == null) return false;
        usedType = pick;
        return TryConsumeExact(pick.Id);
    }

    public bool TryConsumeExact(string lockId)
    {
        using var payment = ReserveExact(lockId);
        if (payment == null) return false;
        payment.Commit();
        return true;
    }

    public ItemResourceReservation ReserveExact(string lockId)
    {
        Owner?.Runtime?.RequireMainThread();
        if (GetCharges(lockId) <= 0) return null;
        reservedCharges[lockId] = reservedCharges.GetValueOrDefault(lockId) + 1;
        return new ItemResourceReservation(1, commit =>
        {
            Decrement(reservedCharges, lockId);
            if (commit) Decrement(charges, lockId);
        }, () => { MarkDataChanged(); NotifyChanged(); });
    }

    private static void Decrement(Dictionary<string, int> counts, string key)
    {
        if (counts[key] == 1) counts.Remove(key);
        else counts[key]--;
    }

    private static bool IsLockedInDesequencer(IGameItem item) =>
        item.Components.InventoryHolder is SlotStorage { Holder: Desequencer machine } &&
        machine.IsActive && ReferenceEquals(machine.InputItem, item);

    public bool CanAbsorb(IGameItem disposableCard)
    {
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || disposableCard == null || disposableCard.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (ReferenceEquals(disposableCard, Owner)) return false;
        if (Owner.Components.Possession?.Owner is not Player player || !ReferenceEquals(disposableCard.Components.Possession?.Owner, player))
            return false;
        if (IsLockedInDesequencer(disposableCard)) return false;
        return TryResolveCardLock(disposableCard, out _);
    }

    private bool TryResolveCardLock(IGameItem disposableCard, out CrateLockType lockType)
    {
        if (Catalog.TryGetLockForCard(disposableCard.Definition.Id, out lockType)) return true;
        if (disposableCard.TryGet<ICrateKeycard>(out var key) && !string.IsNullOrEmpty(key.Access?.Id))
        {
            lockType = key.Access;
            return true;
        }
        lockType = null;
        return false;
    }

    public bool TryAbsorb(IGameItem disposableCard)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanAbsorb(disposableCard) || !TryResolveCardLock(disposableCard, out var lockType))
            return false;
        AddCharge(lockType.Id, 1);
        ItemSound.Play(Owner, SupplyCrates.OpenSound);
        disposableCard.Destroy();
        return true;
    }

    public bool CanWriteOutput(ResourceId targetCardId) => Catalog.TryGetLockForCard(targetCardId, out _);

    public bool TryRecordWrittenOutput(ResourceId targetCardId)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!Catalog.TryGetLockForCard(targetCardId, out var lockType)) return false;
        AddCharge(lockType.Id, 1);
        return true;
    }

    private void AddCharge(string lockId, int delta)
    {
        if (string.IsNullOrEmpty(lockId) || delta <= 0) return;
        int current = charges.TryGetValue(lockId, out int existing) ? existing : 0;
        charges[lockId] = (int)Math.Min(int.MaxValue, (long)current + delta);
        MarkDataChanged();
        NotifyChanged();
    }

    public bool CanUseOn(IGameItem target)
    {
        if (CanAbsorb(target)) return true;
        if (Owner?.Components.Possession?.Owner is Player player && target != null &&
            ReferenceEquals(target.Components.Possession?.Owner, player) &&
            target.Storage is AccessCardStorage { IsLocked: true })
            return true;
        return false;
    }

    public bool TryUseOn(IGameItem target)
    {
        if (target == null) return false;
        if (TryAbsorb(target)) return true;
        if (target.TryGet<ICrateKeycard>(out _) && !CanAbsorb(target))
        {
            ItemSound.Play(Owner, SupplyCrates.WrongCardSound);
            return false;
        }
        if (Owner?.Components.Possession?.Owner is Player player &&
            ReferenceEquals(target.Components.Possession?.Owner, player) &&
            target.Storage is AccessCardStorage { IsLocked: true } &&
            target.TryGet<IItemDropTarget>(out var drop))
            return drop.OnDropItem.Invoke(Owner, ItemDropPhase.Use) == ItemDropResult.Accept;
        return false;
    }

    public bool UseOnDrop(IGameItem target, ItemDropPhase phase)
    {
        if (target == null) return false;
        if (target.TryGet<ICrateKeycard>(out _))
        {
            if (phase == ItemDropPhase.Preview) return CanAbsorb(target);
            if (TryAbsorb(target)) return true;
            ItemSound.Play(Owner, SupplyCrates.WrongCardSound);
            return false;
        }
        return false;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (charges.Count == 0)
        {
            output.Add(new ItemInfoEntry(texts.Empty.Value, null, Presentation.ItemHintStyle.Warning));
        }
        else
        {
            output.Add(new ItemInfoEntry(texts.Header.Value, null, Presentation.ItemHintStyle.Label));
            var catalog = Catalog;
            var emitted = new HashSet<string>(StringComparer.Ordinal);
            var order = catalog.DisplayOrder;
            for (int i = 0; i < order.Count; i++)
            {
                string id = order[i];
                if (charges.TryGetValue(id, out int count) && count > 0 && emitted.Add(id))
                    output.Add(new ItemInfoEntry(texts.Charge.Format(catalog.LabelFor(id), count), null, Presentation.ItemHintStyle.Progress));
            }
            foreach (var entry in charges)
                if (entry.Value > 0 && emitted.Add(entry.Key))
                    output.Add(new ItemInfoEntry(texts.Charge.Format(catalog.LabelFor(entry.Key), entry.Value), null, Presentation.ItemHintStyle.Progress));
        }
        if (context.Host is ShopSession shop && shop.TryGet<UndergroundExchange>(out var exchange) && exchange.Unlocked)
        {
            string raw = shop.Text("Mechanic", "mech_hacked_keycard_exchange");
            string line = !string.IsNullOrEmpty(raw) && !string.Equals(raw, "mech_hacked_keycard_exchange", StringComparison.Ordinal)
                ? raw
                : texts.Exchange.Value;
            output.Add(new ItemInfoEntry(line, null, Presentation.ItemHintStyle.Progress));
        }
        output.Add(new ItemInfoEntry(staysInInput ? texts.StayOn.Value : texts.StayOff.Value, null, Presentation.ItemHintStyle.Progress));
        output.Add(new ItemInfoEntry($"<i>{texts.StayHint.Value}</i>", null, Presentation.ItemHintStyle.Muted));
    }

    private void NotifyChanged()
    {
        Owner?.Components.NotifyInformationChanged();
        Changed?.Invoke();
    }

    public string StateKey => "ps::component/hacked_keycard";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        var map = new JObject();
        foreach (var entry in charges)
            if (entry.Value > 0) map[entry.Key] = entry.Value;
        return new JObject { ["charges"] = map, ["staysInInput"] = staysInInput };
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid hacked keycard schema version.");
        bool nextStay = false;
        if (data?["staysInInput"] is { } stayToken && stayToken.Type != JTokenType.Null)
        {
            if (stayToken.Type != JTokenType.Boolean) throw new ArgumentException("Invalid hacked keycard stay flag.");
            nextStay = (bool)stayToken;
        }
        var parsed = new Dictionary<string, int>(StringComparer.Ordinal);
        if (data?["charges"] is { } mapToken && mapToken.Type != JTokenType.Null)
        {
            if (mapToken is not JObject mapObj) throw new ArgumentException("Invalid hacked keycard charges map.");
            foreach (var prop in mapObj.Properties())
            {
                if (prop.Value.Type != JTokenType.Integer) throw new ArgumentException("Invalid hacked keycard charge count.");
                int count = (int)prop.Value;
                if (count < 0) throw new ArgumentException("Hacked keycard charge count cannot be negative.");
                if (count > 0 && !string.IsNullOrEmpty(prop.Name)) parsed[prop.Name] = count;
            }
        }
        if (reservedCharges.Count != 0) throw new InvalidOperationException("A reserved keycard cannot be restored.");
        charges.Clear();
        foreach (var entry in parsed) charges[entry.Key] = entry.Value;
        staysInInput = nextStay;
    }
}
