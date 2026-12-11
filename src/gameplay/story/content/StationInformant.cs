using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class StationInformant
{
    private const int TipPrice = 50;
    private static readonly ResourceId Visitor = OpeningSchedule.Customer("shadyCustomerInformation");
    private sealed class Lead
    {
        internal readonly ResourceId Event;
        internal int Weight { get; }
        internal int MinDelay { get; }
        internal int MaxDelay { get; }
        internal int MinDuration { get; }
        internal int MaxDuration { get; }
        internal string Prefix { get; }
        internal readonly string[] Lines;
        internal Lead(string id,string prefix,int weight,int minDelay,int maxDelay,int minDuration,int maxDuration,string lines)
        {
            Event = new ResourceId("ps","market_event",id); Prefix = prefix; Weight = weight;
            MinDelay = minDelay; MaxDelay = maxDelay; MinDuration = minDuration; MaxDuration = maxDuration;
            Lines = lines.Split(' ');
        }
    }
    // An asterisk gives the number of interchangeable native variants for that line.
    private static readonly Lead[] leads =
    {
        new("nutrifruitHarvest","harvest",100,1,4,2,4,"intro*3 listen mid*3 outcome*3 conclusion*3"),
        new("badNutrifruitHarvest","bad_harvest",150,3,3,3,3,"1 listen mid last"),
        new("medicalSuppliesShortage","med",150,1,4,2,4,"intro*3 scoop mid*3 conclusion*3"),
        new("storeroom_excavated","storeroom",100,1,1,2,2,"intro*4 mid*4 outcome*4 tomorrow conclusion*4"),
        new("miningExpeditionReturn","mining",100,1,3,1,2,"intro*3 mid*4 outcome*4 timer conclusion*4"),
        new("water_treatment_breakdown","water_breakdown",150,3,3,3,3,"listen 1 2 3 last"),
        new("miner_return_ice_asteroid","ice_miner",100,2,2,2,2,"1 2 3 4 last")
    };
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers,w =>
        {
            var texts = w.Texts.ForSource(w.Source);
            var visitor = CustomerDefinition.Invited(Visitor,"Informant",_ => {},available:shop => shop.GetMarketEvents() != null &&
                leads.Any(l => shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(l.Event,out _) && !shop.GetMarketEvents().OnCooldown(l.Event)));
            CustomerReception.Configure(visitor); visitor.Extend(CustomerPortraits.BlackMarket);
            visitor.LocalizedName = texts.Bind(Visitor,"name");
            visitor.Extend((shop,visit) =>
            {
                var saved = visit.Data;
                var random = GameplayRandom.Current;
                if (saved["lead"] == null)
                {
                    var eligible = leads.Where(l => shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(l.Event,out _) && shop.GetMarketEvents()?.OnCooldown(l.Event) == false).ToArray();
                    if (eligible.Length == 0) return;
                    int draw = random.Next(eligible.Sum(l => l.Weight));
                    var lead = eligible.First(l => (draw -= l.Weight) < 0);
                    saved["lead"] = lead.Event.FullId;
                    saved["delay"] = random.Next(lead.MinDelay,lead.MaxDelay+1);
                    saved["duration"] = random.Next(lead.MinDuration,lead.MaxDuration+1);
                    var fields = new JArray();
                    foreach (var specification in lead.Lines)
                    {
                        var variants = specification.Split('*');
                        fields.Add(lead.Prefix + "_" + variants[0] + (variants.Length > 1 ? "_" + random.Next(1,int.Parse(variants[1])+1) : ""));
                    }
                    saved["lines"] = fields;
                    saved["intro"] = new JArray(random.Next(1,4),random.Next(1,5),random.Next(1,5));
                }
                var id = ResourceId.Parse((string)saved["lead"]);
                var story = (JArray)saved["lines"];
                var intro = (JArray)saved["intro"];
                int delay = (int)saved["delay"], duration = (int)saved["duration"];
                var name = visitor.LocalizedName;
                var buy = new DialogueText(texts.Bind(Visitor,"buy"), " (€" + TipPrice + ")");
                var decline = texts.Bind(Visitor,"decline");
                bool Available() => (bool?)saved["bought"] != true && shop.Player.Get<IPlayerWallet>().Balance >= TipPrice && shop.GetMarketEvents() != null && !shop.GetMarketEvents().OnCooldown(id);
                visit.Set<IConversation>(new Conversation("1",cursor =>
                {
                    if (cursor[0] == 's')
                    {
                        int n = int.Parse(cursor.Substring(1));
                        int argument = n == story.Count - 1 ? duration : delay;
                        return new DialogueLine(name,texts.Bind(Visitor,(string)story[n]).Format(argument),n+1 < story.Count ? "s"+(n+1) : null);
                    }
                    int line=int.Parse(cursor);
                    var text = texts.Bind(Visitor,"intro_"+line+"_"+intro[line-1]);
                    if (line < 3) return new DialogueLine(name,text,(line+1).ToString());
                    return new DialogueLine(name,text,choices:new[] {
                        new DialogueChoice(buy,"s0",Purchase,Available),new DialogueChoice(decline,null,() => shop.TryDismissCustomer())
                    });
                },true));
                void Purchase()
                {
                    if (!Available() || !shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(id,out var marketEvent) || !shop.GetMarketEvents().ScheduleFor(marketEvent,shop.Day+delay,duration)) return;
                    saved["bought"]=true;
                    shop.Player.Get<IPlayerWallet>().Add(-TipPrice);
                    var slip = shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.GeneralSlip,texts.Bind(Visitor,"slip_name").Value,"");
                    slip.Get<IMarketTipSlip>().Issue(marketEvent.Title,delay,duration);
                }
            });
            w.Register(visitor);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w=>w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","customers/informant"),ShopSession.StoreScene,scope=>
        {
            var shop=scope.Scene<ShopSession>();
            scope.On(shop.Events.GetEvent<GenerateShopCustomers>(),queue=>
            {
                if (queue.Contains(Visitor)) { scope.State["last"]=queue.Day; return; }
                if (shop.GetMarketEvents() == null || !shop.Get<RunOpening>().SkipIntro && queue.Day <= 13 || !leads.Any(l=>!shop.GetMarketEvents().OnCooldown(l.Event))) return;
                int since=queue.Day-((int?)scope.State["last"] ?? 0);
                if ((since>=7 || since>=4 && GameplayRandom.Current.Next(100)<25) && queue.TryEnqueue(new ShopVisit(Visitor))) scope.State["last"]=queue.Day;
            });
        },initiallyActive:true)));
    }
}

