using System;
using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

/// <summary>Convenience for authored visits. Other events can use the queue and dialogue independently.</summary>
internal sealed class StoryVisit
{
    internal ResourceId Id { get; }
    internal ResourceId Customer { get; }
    private readonly string name;
    private readonly Func<ShopSession, StoryEventScope, bool> due;
    private readonly Func<ShopSession, StoryEventScope, string, DialogueLine> build;
    private readonly Action<ShopSession, StoryEventScope> onArrival;
    private readonly Action<ShopSession, StoryEventScope> onEnd;
    private readonly bool initiallyActive;
    private readonly CustomerTrade trade;
    private readonly Action<ShopVisit> assemble;
    private readonly bool dismissable, recurring, priority;

    internal StoryVisit(string id, string customer, string name, Func<ShopSession, StoryEventScope, bool> due,
        Func<ShopSession, StoryEventScope, string, DialogueLine> build, Action<ShopSession, StoryEventScope> onArrival = null,
        Action<ShopSession, StoryEventScope> onEnd = null, bool initiallyActive = true, CustomerTrade trade = null,
        bool dismissable = false, bool recurring = false, Action<ShopVisit> assemble = null, bool priority = false)
    {
        Id = new ResourceId("ps", "story", id);
        Customer = new ResourceId("ps", "customer", customer);
        this.name = name; this.due = due; this.build = build; this.onArrival = onArrival;
        this.onEnd = onEnd; this.initiallyActive = initiallyActive; this.trade = trade;
        this.dismissable = dismissable; this.recurring = recurring;
        this.assemble = assemble;
        this.priority = priority;
    }

    internal void Register(RegistrationPlan plan, Action<ShopVisit> portrait, Action<ShopSession, ShopVisit> configure = null, Action<ShopSession> depart = null, int revisitDays = 1, Func<ShopSession, bool> available = null)
    {
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var definition = CustomerDefinition.Invited(Customer, name, _ => { }, depart, available);
            definition.RevisitDays = revisitDays;
            if (portrait != null) definition.Extend(portrait);
            definition.Trade = trade;
            CustomerReception.Configure(definition);
            if (assemble != null) definition.Extend(assemble);
            if (configure != null) definition.Extend(configure);
            w.Register(definition);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(
            StoryEventDefinition.Listen(Id, ShopSession.StoreScene, Mount, initiallyActive)));
    }

    private void Mount(StoryEventScope scope)
    {
        var shop = scope.Scene<ShopSession>();
        bool IsThisVisit() => shop.CurrentVisit?.Customer.Equals(Customer) == true &&
            (due == null || (string)shop.CurrentVisit.Data["story"] == Id.FullId);
        VisitConversation conversation = null;
        void Converse()
        {
            if (conversation == null) scope.Track(conversation = new VisitConversation());
            var visit = shop.CurrentVisit;
            if (!visit.TryGet<IConversation>(out var model) || model is StoryConversation)
            {
                model = new StoryConversation(line => build(shop, scope, line), dismissable) { Cursor = model?.Cursor, Finished = model?.Finished == true };
                visit.Set<IConversation>(model);
                visit.RestoreConversation(model);
            }
            if (model.Finished) return;
            conversation.Binding = shop.Get<DialogueSession>().Open(model, () =>
            {
                onEnd?.Invoke(shop, scope);
                if (ReferenceEquals(shop.CurrentVisit, visit) && shop.CurrentCustomer.Trade == null) shop.TryDismissCustomer();
                if (!recurring) scope.Finish();
            });
        }
        if (due != null)
            scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), morning =>
            {
                if (due(shop, scope))
                    morning.Enqueue(new ShopVisit(Customer, new Newtonsoft.Json.Linq.JObject { ["story"] = Id.FullId }), next: priority);
            });
        scope.On(shop.CustomerArrived, _ =>
        {
            if (!IsThisVisit()) return;
            onArrival?.Invoke(shop, scope);
            Converse();
        });
        if (IsThisVisit()) Converse();
    }

    internal static Func<ShopSession, StoryEventScope, string, DialogueLine> Lines(string speaker, string prefix, int length,
        Action<int, ShopSession, StoryEventScope> after = null) => (shop, scope, key) =>
    {
        int i = int.Parse(key, CultureInfo.InvariantCulture);
        if (i < 1 || i > length) throw new InvalidOperationException("Unknown line " + key);
        return new DialogueLine(Name(speaker), Text(prefix + key), i == length ? null : (i + 1).ToString(CultureInfo.InvariantCulture),
            after == null ? null : () => after(i, shop, scope));
    };

    private sealed class StoryConversation : Conversation
    {
        internal StoryConversation(Func<string, DialogueLine> build, bool allowsDismiss) : base("1", build, allowsDismiss) { }
    }

    private sealed class VisitConversation : IDisposable
    {
        internal IDisposable Binding;
        public void Dispose() => Binding?.Dispose();
    }

    internal static DialogueText Name(string name) => new("ClientName", name);
    internal static DialogueText Text(string key, params object[] args) =>
        new DialogueText("Dialogue", key, args) { Fallback = Rev13DialogueDefaults.For(key) };
}
