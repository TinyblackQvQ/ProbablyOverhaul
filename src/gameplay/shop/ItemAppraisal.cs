using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public sealed class ItemAppraisalOption
{
    public string Id { get; }
    public DialogueText Label { get; }
    public ItemAppraisalOption(string id, DialogueText label)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Label = label ?? throw new ArgumentNullException(nameof(label));
    }
    internal static IReadOnlyList<ItemAppraisalOption> Issues(params string[] ids) =>
        Array.AsReadOnly(Array.ConvertAll(ids, id => new ItemAppraisalOption(id, new DialogueText("UI", "inspection_" + id + "_issues"))));
}

public enum AppraisalResult { Unavailable, Confirmed, Rejected, Denied }

public interface IItemAppraisal : IItemComponent
{
    string ActualState { get; }
    string ClaimedState { get; }
    IReadOnlyList<ItemAppraisalOption> Options { get; }
    /// <summary>Inspectable issues for this type. HasProblem reads the evidence on this particular item.</summary>
    IReadOnlyList<ItemAppraisalOption> InspectionItems { get; }
    bool HasProblem(ItemAppraisalOption option);
    bool MayChallenge(ShopSession shop);
    AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option);
}

/// <summary>Authenticity claimed by the label, physical evidence and trade consequences for this instance.</summary>
public abstract class ItemAppraisal : ItemComponent, IItemAppraisal
{
    private static readonly ItemAppraisalOption genuine = new("genuine", new DialogueText("UI", "inspection_genuine"));
    private static readonly IReadOnlyList<ItemAppraisalOption> affirm = Array.AsReadOnly(new[] { genuine });
    public abstract string ActualState { get; }
    public abstract string ClaimedState { get; }
    public bool Confronted { get; protected set; }
    public abstract IReadOnlyList<ItemAppraisalOption> InspectionItems { get; }
    public abstract bool HasProblem(ItemAppraisalOption option);
    protected abstract void Reveal();
    protected virtual bool CanAffirm => true;
    public IReadOnlyList<ItemAppraisalOption> Options => ClaimedState == "genuine" ? InspectionItems :
        ClaimedState != null && CanAffirm ? affirm : Array.Empty<ItemAppraisalOption>();
    public bool MayChallenge(ShopSession shop) => !Confronted && Options.Count != 0 && shop != null &&
        shop.TradingCounterOpen && shop.CanDiscussTrade && shop.IsCustomerStock(Owner);

    protected virtual string CorrectChallengeLine => "ins_cig_confront_correct";
    protected virtual string DiscountLine => "ins_cig_confront_lower_price";
    protected virtual bool ResolveOnLastLine => false;
    protected virtual Conversation CreateResponse(ShopSession shop, bool dispute, bool correct, Action resolve)
    {
        string first = dispute ? correct ? CorrectChallengeLine : "ins_cig_confront_wrong" : "ins_cig_talk_genuine";
        string next = dispute ? correct ? DiscountLine : null : correct ? "ins_cig_talk_thanks" : "ins_cig_talk_genuine_deny";
        var speaker = shop.CurrentCustomerName;
        return new Conversation("claim", key =>
        {
            bool opening = key == "claim";
            bool playerSpeaks = opening && !dispute;
            string following = opening && next != null ? "reply" : null;
            return new DialogueLine(playerSpeaks ? null : speaker, new DialogueText("Mechanic", opening ? first : next),
                following, ResolveOnLastLine && following == null ? resolve : null)
            {
                Position = playerSpeaks ? DialogueSpeakerPosition.Player : DialogueSpeakerPosition.Customer,
                Enter = !ResolveOnLastLine && opening ? resolve : null
            };
        });
    }

    public AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option)
    {
        if (!MayChallenge(shop)) return AppraisalResult.Unavailable;
        bool offered = false;
        foreach (var candidate in Options) if (ReferenceEquals(candidate, option)) { offered = true; break; }
        if (!offered) return AppraisalResult.Unavailable;

        var visit = shop.CurrentVisit;
        bool dispute = !ReferenceEquals(option, genuine);
        bool correct = dispute ? HasProblem(option) : ActualState == "genuine";
        var response = CreateResponse(shop, dispute, correct, Apply);
        if (shop.Conversation.IsActive) shop.Conversation.Close();
        shop.Conversation.Open(response);
        return correct ? AppraisalResult.Confirmed : dispute ? AppraisalResult.Rejected : AppraisalResult.Denied;

        void Apply()
        {
            if (shop.CurrentVisit != visit || !shop.IsCustomerStock(Owner)) return;
            if (correct)
            {
                Confronted = true;
                Reveal();
                shop.TryConsign(Owner, Trading.TradeValue.Of(Owner), applyMarket: true, adjustmentPercent: -15, adjustmentReason: Trading.TradePriceReasons.InspectionId);
            }
            if (dispute == correct) return;
            var standing = visit.TryGet<ICustomerFaction>(out var affiliation) ? affiliation.GetStanding(shop.Player) :
                shop.Player.Reputation.ForFaction(FactionRanks.Lower);
            standing?.Change(correct ? 2 : -2);
        }
    }
}
