using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Installed on a buyer. Called when the player offers an accepted item on the weighing counter and before payment.
/// Return true if inspection changed the offer and this sale must be reconsidered.</summary>
public interface ICustomerSaleInspection : IComponent
{
    bool Inspect(ShopSession shop, ShopVisit buyer, IGameItem offer);
    void Resume(ShopSession shop, ShopVisit buyer);
}

internal sealed class CustomerChemicalInspection : ICustomerSaleInspection
{
    private static readonly ResourceId message = new("ps","dialogue","chemical_label_exposed");
    internal static readonly CustomerChemicalInspection Instance = new();
    public bool Inspect(ShopSession shop, ShopVisit buyer, IGameItem offer)
    {
        int found = 0;
        void Check(IGameItem item)
        {
            if (item.Storage is not ILockableStorage { IsLocked: true } && item.Components.Contents is { } contents)
                foreach (var child in contents.ContainedItems) Check(child);
            if (!item.TryGet<IFinishedChemical>(out var chemical) || !chemical.TryExposePurity()) return;
            found++;
            int grade = chemical.ActualGrade;
            buyer.Data[message.FullId] ??= (uint)grade < ShopChemicalProduct.Grades.Length ? ShopChemicalProduct.Grades[grade] : "generic";
        }
        Check(offer);
        if (found == 0) return false;
        if ((!buyer.TryGet<ICustomerIdentity>(out var identity) || !identity.IsAug) && buyer.TryGet<ICustomerFaction>(out var side))
            side.GetStanding(shop.Player)?.Change(-4d * found);
        Resume(shop,buyer);
        return true;
    }
    public void Resume(ShopSession shop, ShopVisit buyer)
    {
        if (shop.Conversation.IsActive || (string)buyer.Data[message.FullId] is not { } field) return;
        var speaker = shop.CurrentCustomer.LocalizedName ?? (DialogueText)shop.CurrentCustomer.Name;
        shop.Conversation.Open(new Conversation("exposure", _ => new DialogueLine(speaker,
            shop.Texts.ForSource(message.Source).Bind(message,field,"That label is a lie. I'll count it for what it really is."),
            leave: () => buyer.Data.Remove(message.FullId)),true));
    }
}
