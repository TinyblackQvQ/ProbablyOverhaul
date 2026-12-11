using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Content;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public enum CounterAction { Report, Draw, Holster, Shoot }
public enum SecurityOutcome { None, WantedCapture, IllegalGoods, FalseAlarm, Aug, Innocent, SurvivedShot }

public sealed class CounterInteraction
{
    public ShopSession Shop { get; }
    public Player Player => Shop.Player;
    public ShopVisit Customer { get; }
    public CounterAction Action { get; }
    public SecurityOutcome Outcome { get; private set; }
    private CounterReportEvidence? evidence;
    /// <summary>Evidence evaluated once for this action, before settlement changes ownership.</summary>
    public CounterReportEvidence Evidence => evidence ??= Shop.Get<CounterSecuritySession>().SecurityRulesFor(Customer).EvaluateEvidence(Shop, Customer);
    public void Resolve(SecurityOutcome outcome)
    {
        if (Outcome != SecurityOutcome.None || outcome == SecurityOutcome.None || Action is not (CounterAction.Report or CounterAction.Shoot))
            throw new InvalidOperationException("The current interaction cannot be resolved with this outcome.");
        Outcome = outcome;
    }
    internal CounterInteraction(ShopSession shop, ShopVisit visit, CounterAction action, CounterReportEvidence? evidence = null)
    { Shop = shop; Customer = visit; Action = action; this.evidence = evidence; }
}

public interface ICustomerIdentity : IComponent
{
    bool IsSecurityOfficer { get; }
    bool IsAug { get; }
}

public interface ICounterSecuritySubject : IComponent
{
    CounterSecurityProfile Profile { get; }
    bool Accepts(CounterInteraction interaction);
    void Handle(CounterInteraction interaction);
    /// <summary>Apply the visitor's authored consequence when the report or completed shootout settles.</summary>
    void OnResolved(CounterInteraction interaction);
}

/// <summary>Creates the visitor's reaction once when the equipped view opens.</summary>
public sealed class CounterAimReaction : IComponent
{
    public Func<ShopSession,Dialogue.DialogueLine[]> Open { get; }
    public CounterAimReaction(Func<ShopSession,Dialogue.DialogueLine[]> open) => Open = open ?? throw new ArgumentNullException(nameof(open));
    public CounterAimReaction(Dialogue.DialogueLine line) : this(_ => new[] { line }) {}

    internal static readonly ResourceId TextId = new("ps","interaction","counter_aim");
    internal static CounterAimReaction RandomLines(bool obvious) => new(shop =>
    {
        var random = Gameplay.GameplayRandom.Current;
        var first = (obvious ? "overt_first_" : "first_") + random.Next(obvious ? 3 : 5);
        var second = (obvious ? "overt_second_" : "second_") + random.Next(3);
        return new[] { new Dialogue.DialogueLine(null,shop.Texts.Bind(TextId,first)), new Dialogue.DialogueLine(null,shop.Texts.Bind(TextId,second)) };
    });
}

/// <summary>Optional dialogue following a shot that resolves a counter encounter.</summary>
public interface IShotConversation : IComponent
{
    Dialogue.IConversation OpenShot(ShopSession shop, ShopVisit customer, SecurityOutcome outcome, string cursor);
}

/// <summary>Common officer arrival and verdict for a shop. Return null for a stage without dialogue.
/// A visitor's IShotConversation takes precedence for its verdict. The session persists the active line.</summary>
public interface ICounterShotDialogue : IShotConversation
{
    Dialogue.IConversation OpenArrival(ShopSession shop, ShopVisit customer, SecurityOutcome outcome, string cursor);
}

public interface IArrestConversation : IComponent
{
    Dialogue.IConversation OpenArrest(ShopSession shop, ShopVisit customer, SecurityOutcome outcome, string cursor);
}

/// <summary>Rules authored on each visitor during assembly. Replacement security behaviors can use the same settings.</summary>
public class CounterSecurityProfile
{
    public bool Arrestable { get; set; } = true;
    public bool ReportDuringDialogue { get; set; }
    public bool ForceShootable { get; set; }
    /// <summary>Keep this visit and its interrupted conversation when the player puts the sidearm away.</summary>
    public bool HolsterResumesDialogue { get; set; }
    public bool NonShootable { get; set; }
    public bool IsSecurityOfficer { get; set; }
    public bool DegradeFactionOnGoodsReport { get; set; } = true;
    public int ReportFactionChange { get; set; } = -6;
    public bool IsAug { get; set; }
    public bool ShotCountsAsCapture { get; set; }
    public bool SurvivesShot { get; set; }
    public Func<CounterInteraction,bool> InterceptReport { get; set; }
    public Action<CounterInteraction> Respond { get; set; }
}

/// <summary>Default behavior for one visitor.</summary>
public sealed class CounterSecuritySubject : CounterSecurityProfile, ICounterSecuritySubject, ICustomerIdentity, IArrestConversation
{
    public CounterSecurityProfile Profile => this;
    public bool Accepts(CounterInteraction c)
    {
        var willing = c.Shop.Get<DialogueSession>().AllowsDismiss;
        c.Customer.TryGet<IBargaining>(out var bargaining);
        var pressure = bargaining as IVisitPressure;
        return c.Action switch
        {
            CounterAction.Report => pressure?.Coerced != true && (Arrestable && willing || ReportDuringDialogue && !willing),
            CounterAction.Draw or CounterAction.Shoot => !(c.Customer.TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer) && !NonShootable && pressure?.Threatened != true && (ForceShootable || willing && Arrestable),
            CounterAction.Holster => true,
            _ => false
        };
    }
    public Dialogue.IConversation OpenArrest(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor)
    {
        if (outcome == SecurityOutcome.Aug)
        {
            string[] lines = { "sec_aug_gone","sec_aug_if_you_see","sec_aug_shoot_on_sight","sec_aug_hacked_comms","sec_aug_stay_safe" };
            return new Dialogue.Conversation(cursor,key =>
            {
                int i = key == "alarm" ? -1 : Array.IndexOf(lines,key);
                var next = i + 1 < lines.Length ? lines[i + 1] : null;
                return new Dialogue.DialogueLine("SEC",key == "alarm" ? (Dialogue.DialogueText)"" : new Dialogue.DialogueText("Dialogue",key),next,
                    next == null ? null : () => visit.Data["arrest.line"] = next);
            });
        }
        bool criminal = outcome == SecurityOutcome.WantedCapture;
        visit.Data["arrest.client"] ??= (criminal ? "dialog_arrest_criminal_" : "dialog_arrest_client_") + Gameplay.GameplayRandom.Current.Next(1,criminal ? 7 : 6);
        visit.Data["arrest.officer"] ??= "dialog_arrest_sec_" + Gameplay.GameplayRandom.Current.Next(1,7);
        return new Dialogue.Conversation(cursor, key =>
        {
            string next = key switch { "alarm" => "customer", "customer" => "officer", _ => null };
            string line = key switch { "alarm" => "dialog_arrest_alarm_reaction", "customer" => (string)visit.Data["arrest.client"], _ => (string)visit.Data["arrest.officer"] };
            Dialogue.DialogueText name = key == "officer" ? "SEC" : shop.CurrentCustomerName;
            return new Dialogue.DialogueLine(name,new Dialogue.DialogueText("Dialogue",line),next, next == null ? null : () => visit.Data["arrest.line"] = next);
        },false);
    }

    public void Handle(CounterInteraction c)
    {
        if (c.Action == CounterAction.Report && InterceptReport?.Invoke(c) == true) return;
        if (c.Action is CounterAction.Report or CounterAction.Shoot)
        {
            bool aug = c.Customer.TryGet<ICustomerIdentity>(out var identity) && identity.IsAug;
            bool wanted = c.Customer.TryGet<IWantedCustomer>(out var warrant) && warrant.IsWanted;
            SecurityOutcome outcome;
            if (c.Action == CounterAction.Shoot)
                outcome = SurvivesShot ? SecurityOutcome.SurvivedShot : aug ? SecurityOutcome.Aug : ShotCountsAsCapture && wanted ? SecurityOutcome.WantedCapture : SecurityOutcome.Innocent;
            else outcome = aug ? SecurityOutcome.Aug : wanted ? SecurityOutcome.WantedCapture :
                c.Evidence.Illegal ? SecurityOutcome.IllegalGoods : SecurityOutcome.FalseAlarm;
            c.Resolve(outcome);
        }
        if (c.Outcome == SecurityOutcome.None) Respond?.Invoke(c);
    }
    public void OnResolved(CounterInteraction interaction)
    {
        if (ReportFactionChange != 0 && interaction.Outcome is SecurityOutcome.WantedCapture or SecurityOutcome.FalseAlarm &&
            interaction.Customer.TryGet<ICustomerFaction>(out var origin))
            origin.GetStanding(interaction.Player)?.Change(ReportFactionChange);
        Respond?.Invoke(interaction);
    }
}

public readonly struct CounterReportEvidence
{
    public bool Illegal { get; }
    public long Reward { get; }
    public int Severity { get; }
    public CounterReportEvidence(bool illegal, long reward, int severity)
    { Illegal = illegal; Reward = reward; Severity = severity; }
}

/// <summary>Shop-wide evidence and settlement. A visitor may bind its own rules for that visit.</summary>
public interface ICounterSecurityRules : IComponent
{
    CounterReportEvidence EvaluateEvidence(ShopSession shop, ShopVisit visit);
    void Settle(CounterInteraction action);
}

public readonly struct CounterEvidenceContext
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public CounterReportEvidence DefaultEvidence { get; }

    public CounterEvidenceContext(ShopSession shop, ShopVisit visit, CounterReportEvidence defaultEvidence)
    {
        Shop = shop;
        Visit = visit;
        DefaultEvidence = defaultEvidence;
    }
}

public sealed class CounterSecurityPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = ResourceId.Parse("ps::counter_security_policy/default");

    public ResourceId ReportFactionId { get; set; } = FactionRanks.Security;
    public long BaseReportReward { get; set; } = 50;
    public decimal StolenGoodsRewardRate { get; set; } = .04m;
    public HandlerSlot<Func<CounterEvidenceContext, CounterReportEvidence>> EvaluateEvidenceHandler { get; }
    public HandlerSlot<Action<CounterInteraction>> SettleHandler { get; }

    public CounterSecurityPolicyDefinition(ResourceId id) : base(id)
    {
        EvaluateEvidenceHandler = DefineFunction<Func<CounterEvidenceContext, CounterReportEvidence>>(
            static ctx => ctx.DefaultEvidence, "counter_security/evaluate_evidence");
        SettleHandler = DefineFunction<Action<CounterInteraction>>(
            static interaction => DefaultCounterSecurityRules.ApplyDefaultSettle(interaction), "counter_security/settle");
    }
}

public class DefaultCounterSecurityRules : ICounterSecurityRules
{
    internal static void Register(ProbablyOverhaul.Content.RegistrationPlan plan)
    {
        plan.OnRegister(ProbablyOverhaul.Content.BuiltInFlows.CounterSecurityPolicies, writer =>
            writer.Register(new CounterSecurityPolicyDefinition(CounterSecurityPolicyDefinition.DefaultId)));
        plan.OnRegister(ProbablyOverhaul.Content.BuiltInFlows.Customers, writer =>
            writer.OnShopCreated(shop =>
            {
                shop.Catalog.Results.Get(BuiltInFlows.CounterSecurityPolicies).TryGet(CounterSecurityPolicyDefinition.DefaultId, out var policy);
                shop.Set<ICounterSecurityRules>(policy == null ? Instance : new DefaultCounterSecurityRules(policy));
            }));
    }

    internal static readonly DefaultCounterSecurityRules Instance = new(null);
    private readonly CounterSecurityPolicyDefinition policy;
    public DefaultCounterSecurityRules(CounterSecurityPolicyDefinition policy = null) => this.policy = policy;

    private static readonly ResourceId manslaughter = new("ps", "crime", "manslaughter");
    private static readonly ResourceId reputationNotice = new("ps","window","reputation");

    public CounterReportEvidence EvaluateEvidence(ShopSession shop, ShopVisit visit)
    {
        int highest = 0;
        decimal reward = policy?.BaseReportReward ?? 50;
        decimal stolenRate = policy?.StolenGoodsRewardRate ?? .04m;
        bool illegal = false;
        foreach (var root in VisitTradeStock.Items(shop.CurrentVisit)) Inspect(root);
        var defaultEvidence = new CounterReportEvidence(illegal, (long)Math.Min(long.MaxValue, reward), highest);
        return policy != null
            ? policy.EvaluateEvidenceHandler.Value(new CounterEvidenceContext(shop, visit, defaultEvidence))
            : defaultEvidence;

        long Inspect(IGameItem item)
        {
            if (shop.Player.HeldItems.Contains(item)) return 0;
            // A merchant's stock is judged under the merchant's title, independently of the player's permits.
            int level = item.LevelFor(null);
            highest = Math.Max(highest,level);
            reward += level switch { 2 => 25, 3 => 40, 4 => 60, _ => 0 };
            illegal |= level >= 2;
            decimal value = item.UnitValue;
            if (item.Components.Contents is { } contents && item.Storage is not ILockableStorage { IsLocked: true })
            {
                bool sellsContents = item.TryGet<ITradeContents>(out var tradeContents);
                var tradable = sellsContents && !ReferenceEquals(contents,tradeContents)
                    ? new System.Collections.Generic.HashSet<IGameItem>(tradeContents.ContainedItems,ItemReferenceComparer.Instance) : null;
                foreach (var child in contents.ContainedItems)
                {
                    long childValue = Inspect(child);
                    if (sellsContents && (tradable == null || tradable.Contains(child))) value += childValue;
                }
            }
            long customerValue = (long)Math.Clamp(value,0,long.MaxValue);
            if (item.TryGet<IStolenGoods>(out var provenance) && provenance.IsStolen)
            { illegal = true; reward += decimal.Round(customerValue * stolenRate); }
            return customerValue;
        }
    }
    private static long AdjustReward(Player player, long value)
    {
        decimal multiplier = player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.ReportRewardMultiplier, out decimal effect) ? effect : 1m;
        if (multiplier > 1m && value >= long.MaxValue / multiplier) return long.MaxValue;
        return (long)decimal.Round(value * multiplier);
    }

    public void Settle(CounterInteraction c)
    {
        if (policy != null) policy.SettleHandler.Value(c);
        else ApplyDefaultSettle(c);
    }

    public static void ApplyDefaultSettle(CounterInteraction c)
    {
        var securityFaction = c.Shop.Catalog.Results.Get(BuiltInFlows.CounterSecurityPolicies)
            .TryGet(CounterSecurityPolicyDefinition.DefaultId, out var policyDef)
            ? policyDef.ReportFactionId
            : FactionRanks.Security;
        var flags = c.Player.Get<StoryFlags>();
        var visit = c.Customer;
        long oldBalance = c.Player.Get<IPlayerWallet>().Balance;
        var factionNames = c.Shop.Catalog.Factions;
        string degradedFaction = null;
        int securityGain = 0;
        void TrackChange(ResourceId id,int delta)
        {
            if (delta == 0) return;
            c.Player.Get<PlayerReputation>().ForFaction(id).Change(delta);
            foreach (var faction in factionNames)
                if (id.Equals(faction.Id))
                {
                    var message = c.Shop.Texts.Bind(reputationNotice,delta > 0 ? "gained" : "lost");
                    c.Shop.Announce(message.Format(faction.Name.ResolveIn(c.Shop.Texts,c.Shop.Text)));
                    break;
                }
        }
        switch (c.Outcome)
        {
            case SecurityOutcome.WantedCapture:
                var wanted = visit.Get<IWantedCustomer>();
                c.Player.Get<IPlayerWallet>().Add(Math.Min(long.MaxValue - c.Player.Get<IPlayerWallet>().Balance, AdjustReward(c.Player, wanted.Bounty)));
                TrackChange(securityFaction,(int)Math.Min(int.MaxValue, AdjustReward(c.Player,5)));
                if (visit.TryGet<WantedNoticeReference>(out var posted)) flags.Set("arrested/" + posted.NoticeId.FullId,true);
                break;
            case SecurityOutcome.IllegalGoods:
                c.Player.Get<IPlayerWallet>().Add(Math.Min(long.MaxValue - c.Player.Get<IPlayerWallet>().Balance, AdjustReward(c.Player, c.Evidence.Reward)));
                securityGain = (int)Math.Min(int.MaxValue, AdjustReward(c.Player,c.Evidence.Severity));
                TrackChange(securityFaction, securityGain);
                if (visit.Get<ICounterSecuritySubject>().Profile.DegradeFactionOnGoodsReport &&
                    visit.TryGet<ICustomerFaction>(out var origin) && origin.GetStanding(c.Player) != null)
                {
                    foreach (var faction in factionNames)
                    {
                        if (!origin.Faction.Equals(faction.Id)) continue;
                        string key = "reportedFactionPenalty/" + faction.Id.FullId;
                        int penalty = flags.Get(key, -8);
                        TrackChange(faction.Id, penalty);
                        flags.Set(key, Math.Max(-20, penalty - 2));
                        degradedFaction = faction.Name.ResolveIn(c.Shop.Texts, c.Shop.Text);
                        break;
                    }
                }
                break;
            case SecurityOutcome.FalseAlarm:
                TrackChange(securityFaction,-8);
                if (c.Player.Get<IPlayerWallet>().Balance >= 100) c.Player.Get<IPlayerWallet>().Add(-50);
                flags.Set("security.wrongfulReports",flags.Get<int>("security.wrongfulReports")+1);
                c.Shop.RecordBusiness(BusinessStatEvent.WrongfulReport);
                break;
            case SecurityOutcome.Aug when c.Action == CounterAction.Shoot:
                c.Player.Get<IPlayerWallet>().Add(Math.Clamp(100 + c.Shop.Day - flags.Get(ShopStoryContent.AugIntroducedDay,c.Shop.Day),100,250));
                TrackChange(FactionRanks.Revolution,2); TrackChange(FactionRanks.Market,2); TrackChange(FactionRanks.Lower,2); TrackChange(securityFaction,8);
                break;
            case SecurityOutcome.Innocent:
                if (visit.TryGet<IWantedCustomer>(out var victim) && victim.IsWanted &&
                    visit.TryGet<WantedNoticeReference>(out var notice)) flags.Set("arrested/" + notice.NoticeId.FullId,true);
                int fine = c.Shop.Day >= 50 ? 750 : c.Shop.Day >= 25 ? 500 : 250;
                c.Shop.Get<ShopInvestigation>().Record(c.Player, manslaughter, fine);
                TrackChange(FactionRanks.Revolution,-10); TrackChange(FactionRanks.Market,-10); TrackChange(FactionRanks.Lower,-15); TrackChange(securityFaction,-15);
                break;
        }
        string T(string key,params object[] args) => string.Format(c.Shop.Text("Mechanic",key),args);
        long payment = c.Player.Get<IPlayerWallet>().Balance-oldBalance;
        var identity = visit.TryGet<WantedNoticeReference>(out var warrant)
            ? c.Shop.Catalog.Results.Get(BuiltInFlows.WantedNotices)[warrant.NoticeId].Name : c.Shop.CurrentCustomerName;
        int wrongful = flags.Get<int>("security.wrongfulReports");
        string body = c.Outcome switch {
            SecurityOutcome.WantedCapture => T(c.Action == CounterAction.Shoot ? "mech_report_shot_wanted_body" : "mech_report_wanted_body",
                payment,identity?.ResolveIn(c.Shop.Texts,c.Shop.Text)) + "\n\n" + T("mech_report_rep_improved"),
            SecurityOutcome.IllegalGoods => T(securityGain > 0 ? "mech_report_contraband_body" : "mech_report_thief_body",payment) + "\n\n" + T("mech_report_rep_slightly_improved") +
                (degradedFaction == null ? "" : T("mech_report_faction_degraded", degradedFaction)),
            SecurityOutcome.FalseAlarm => T("mech_report_wrongful")+(payment < 0 ? T("mech_report_fine",-payment) : "") +
                (wrongful == 4 ? T("mech_report_next_arrest") : wrongful == 3 ? T("mech_report_severe_consequences") : "") +
                "\n\n" + T("mech_report_rep_decreased"),
            SecurityOutcome.Aug when c.Action == CounterAction.Shoot => T("mech_aug_kill_slip",payment),
            _ => null
        };
        if (body != null) c.Shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.Slip,T("mech_report_title"),body);
    }
}

public interface IStolenGoods : IItemComponent
{
    bool IsStolen { get; }
    int Heat { get; }
    void SetStolen(bool value);
    void SetHeat(int heat);
}

public sealed class CounterSecuritySession : ProbablyOverhaul.Components.IComponent
{
    private readonly ShopSession ownerShop;
    internal CounterSecuritySession(ShopSession shop) => ownerShop = shop;
    public bool TryAct(Player player, ShopVisit customer, CounterAction action)
    {
        if (customer == null || !ReferenceEquals(ownerShop.Player,player) || !ReferenceEquals(ownerShop.CurrentVisit,customer) ||
            !ownerShop.Get<ShopStorefront>().IsShutterOpen || ownerShop.Get<ShopTravel>().IsOutside || ownerShop.Get<RunOutcome>().Ending != null || !customer.TryGet<ICounterSecuritySubject>(out var subject)) return false;
        return DispatchSecurity(subject, new CounterInteraction(ownerShop,customer,action));
    }

    internal static void Register(Content.RegistrationPlan plan) => plan.OnRegister(Content.BuiltInFlows.Customers, writer =>
    {
        writer.OnShopCreated(shop =>
        {
            shop.Set(new CounterSecuritySession(shop));
            shop.VisitLeaving += s => s.Get<CounterSecuritySession>().aimingAt = null;
        });
        writer.Edit(writer.Shop.VisitInteractive).RegBefore(static (ref Content.FunctionCall<ShopSession, bool> call) =>
        {
            if (Escorting(call.Arguments.CurrentVisit)) call.Return(false);
        });
        writer.Edit(writer.Shop.ResumeVisit).RegBefore(static (ref Content.FunctionCall<ShopSession, bool> call) =>
        {
            if (call.Arguments.Get<CounterSecuritySession>().ResumeArrest(restoring: true)) call.Return(true);
        });
    });

    private ShopVisit aimingAt;
    private bool handlingSecurity;
    internal event Action<ShopVisit> ReportEscortRequested;
    internal event Action<SecurityOutcome> ShotStarted;
    internal static bool Escorting(ShopVisit visit) => (bool?)visit?.Data["arrest.departing"] == true;
    private void RequestReportEscort(ShopVisit visit)
    {
        if (ownerShop.CurrentVisit != visit) return;
        visit.Data["arrest.departing"] = true;
        if (ReportEscortRequested is { } escort) escort(visit);
        else FinishReportEscort(visit);
    }
    internal void FinishReportEscort(ShopVisit visit)
    {
        if (visit == null || ownerShop.CurrentVisit != visit || !Escorting(visit)) return;
        visit.Data.Remove("arrest.departing");
        visit.Data.Remove("arrest.line");
        var row = visit.Data["arrest.evidence"] as Newtonsoft.Json.Linq.JArray;
        var report = new CounterInteraction(ownerShop, visit, CounterAction.Report, row == null ? null :
            new CounterReportEvidence((bool)row[0], (long)row[1], (int)row[2]));
        report.Resolve((SecurityOutcome)visit.Data.Value<int>("arrest.outcome"));
        try
        {
            SecurityRulesFor(visit).Settle(report);
            ownerShop.Events.Publish(report);
        }
        finally { if (ownerShop.CurrentVisit == visit) ownerShop.Depart(); }
    }
    public bool IsAiming => aimingAt != null && ReferenceEquals(aimingAt, ownerShop.CurrentVisit);
    public ICounterSecurityRules SecurityRulesFor(ShopVisit visit)
    {
        if (visit == null) throw new ArgumentNullException(nameof(visit));
        return visit.TryGet<ICounterSecurityRules>(out var rules) ? rules : ownerShop.Get<ICounterSecurityRules>();
    }

    internal bool CanDrawSidearm => SidearmUnlocked && ownerShop.CurrentVisit != null &&
        (bool?)ownerShop.CurrentVisit.Data["security.resolved"] != true && ownerShop.CurrentVisit.TryGet<ICounterSecuritySubject>(out var subject) &&
        subject.Accepts(new CounterInteraction(ownerShop,ownerShop.CurrentVisit,CounterAction.Draw));
    internal bool CanReportVisitor => ownerShop.CurrentVisit != null && (bool?)ownerShop.CurrentVisit.Data["security.resolved"] != true &&
        !ownerShop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReportsIgnored) &&
        ownerShop.CurrentVisit.TryGet<ICounterSecuritySubject>(out var subject) &&
        subject.Accepts(new CounterInteraction(ownerShop,ownerShop.CurrentVisit,CounterAction.Report));
    public bool SidearmUnlocked => ownerShop.Player.Get<StoryFlags>().Get<bool>(ShopStoryContent.SidearmUnlocked);
    public IEventSource<CounterInteraction> CounterActions => ownerShop.Events.GetEvent<CounterInteraction>();

    /// <summary>Resolve a scripted arrest after the visitor takes custody of the evidence.</summary>
    public bool TryArrestForStolenGoods(ShopVisit visitor, IGameItem evidence)
    {
        ownerShop.RequireServiceAccess();
        if (visitor == null || ownerShop.CurrentVisit != visitor || evidence == null || !VisitTradeStock.Contains(ownerShop.CurrentVisit, evidence) ||
            !ownerShop.Get<ShopStorefront>().IsShutterOpen || ownerShop.Get<ShopTravel>().IsOutside || ownerShop.Get<RunOutcome>().Ending != null ||
            !visitor.TryGet<ICounterSecuritySubject>(out var subject)) return false;
        var interaction = new CounterInteraction(ownerShop, visitor, CounterAction.Report);
        interaction.Resolve(SecurityOutcome.IllegalGoods);
        return DispatchSecurity(subject, interaction);
    }

    private bool DispatchSecurity(ICounterSecuritySubject subject, CounterInteraction c)
    {
        ownerShop.RequireServiceAccess();
        if (handlingSecurity || (bool?)c.Customer.Data["security.resolved"] == true) return false;
        if (c.Outcome == SecurityOutcome.None && (c.Action == CounterAction.Report && ownerShop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReportsIgnored) ||
            c.Action == CounterAction.Draw && (!SidearmUnlocked || IsAiming) ||
            c.Action is CounterAction.Holster or CounterAction.Shoot && !IsAiming || !subject.Accepts(c))) return false;
        handlingSecurity = true;
        try
        {
            if (c.Action == CounterAction.Draw) aimingAt = c.Customer;
            if (c.Action == CounterAction.Holster) aimingAt = null;
            if (c.Outcome == SecurityOutcome.None) subject.Handle(c);
            if (c.Outcome == SecurityOutcome.None)
            {
                if (c.Action == CounterAction.Shoot) ShotStarted?.Invoke(c.Outcome);
                ownerShop.Events.Publish(c);
                if (c.Action == CounterAction.Holster && c.Customer == ownerShop.CurrentVisit && subject.Profile?.HolsterResumesDialogue != true)
                    ownerShop.Depart();
                return true;
            }
            var visit = c.Customer;
            visit.Data["security.resolved"] = true;
            bool shot = c.Action == CounterAction.Shoot;
            visit.Data["arrest.shot"] = shot;
            visit.Data["arrest.outcome"] = (int)c.Outcome;
            visit.Data["arrest.line"] = shot ? "0" : "alarm";
            if (shot)
            {
                aimingAt = null;
                visit.Data["arrest.arrival"] = c.Outcome != SecurityOutcome.SurvivedShot;
            }
            else
            {
                if (c.Outcome == SecurityOutcome.IllegalGoods)
                {
                    var captured = c.Evidence;
                    visit.Data["arrest.evidence"] = new Newtonsoft.Json.Linq.JArray(captured.Illegal, captured.Reward, captured.Severity);
                }
                subject.OnResolved(c);
            }
            if (ownerShop.CurrentVisit == visit)
            {
                ownerShop.Get<DialogueSession>().Close();
                if (!ResumeArrest()) ownerShop.Depart();
            }
            if (shot) ShotStarted?.Invoke(c.Outcome);
            return true;
        }
        finally { handlingSecurity = false; }
    }
    internal bool ResumeArrest(bool restoring = false)
    {
        var visit = ownerShop.CurrentVisit;
        if (visit?.Data.Value<string>("arrest.line") is not string first) return false;
        var outcome = (SecurityOutcome)visit.Data.Value<int>("arrest.outcome");
        if (!visit.Data.Value<bool>("arrest.shot"))
        {
            var response = !Escorting(visit) && visit.TryGet<IArrestConversation>(out var script)
                ? script.OpenArrest(ownerShop, visit, outcome, first) : null;
            if (response == null) RequestReportEscort(visit);
            else ownerShop.Get<DialogueSession>().Open(response, () => RequestReportEscort(visit));
            return true;
        }
        ownerShop.TryGet<ICounterShotDialogue>(out var common);
        if (visit.Data.Value<bool>("arrest.arrival"))
            OpenStage(common?.OpenArrival(ownerShop, visit, outcome, first), OpenVerdict);
        else
        {
            var verdict = visit.TryGet<IShotConversation>(out var shot) ? shot : common;
            OpenStage(verdict?.OpenShot(ownerShop, visit, outcome, first), FinishShot);
        }
        return true;

        void OpenStage(Dialogue.IConversation model, Action completed)
        {
            if (model == null) { completed(); return; }
            if (restoring) model.Cursor = first;
            ownerShop.Get<DialogueSession>().Open(model, completed, cursor => visit.Data["arrest.line"] = cursor);
        }

        void OpenVerdict()
        {
            if (ownerShop.CurrentVisit != visit) return;
            visit.Data.Remove("arrest.arrival");
            visit.Data["arrest.line"] = "0";
            ResumeArrest();
        }

        void FinishShot()
        {
            if (ownerShop.CurrentVisit != visit || !visit.Data.Remove("arrest.line")) return;
            var resolved = new CounterInteraction(ownerShop, visit, CounterAction.Shoot);
            resolved.Resolve(outcome);
            visit.Get<ICounterSecuritySubject>().OnResolved(resolved);
            SecurityRulesFor(visit).Settle(resolved);
            try { ownerShop.Events.Publish(resolved); }
            finally { if (ownerShop.CurrentVisit == visit) ownerShop.Depart(); }
        }
    }
    /// <summary>Roots held under the current customer's title, including queued offers and the commission workpiece.</summary>
}

internal sealed class ItemProvenance : ItemComponent, IStolenGoods, IItemStateComponent
{
    public int Heat { get; private set; }
    public bool IsStolen => Heat > 0;
    public void SetStolen(bool value)
    {
        Owner?.Runtime?.RequireMainThread();
        if (IsStolen == value) return;
        SetHeat(value ? Owner.Definition.DefaultUnitValue switch { <= 17 => 0, < 50 => 25, < 85 => 50, < 140 => 75, _ => 100 } : 0);
    }
    public void SetHeat(int heat)
    {
        Owner?.Runtime?.RequireMainThread();
        if (heat < 0) throw new ArgumentOutOfRangeException(nameof(heat));
        if (Heat == heat) return;
        Heat = heat;
        MarkDataChanged();
    }
    public string StateKey => "ps::component/provenance";
    public int SchemaVersion => 1;
    public Newtonsoft.Json.Linq.JObject SaveData() => new() { ["heat"] = Heat };
    public void ReadData(Newtonsoft.Json.Linq.JObject data,int version)
    {
        if (version != 1 || data["heat"]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer || data.Value<int>("heat") < 0) throw new ArgumentException("Invalid provenance.");
        Heat = data.Value<int>("heat");
    }
}
