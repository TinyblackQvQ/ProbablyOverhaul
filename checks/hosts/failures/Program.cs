using ProbablyOverhaul.Components;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Trading;

int failed = 0;
void Check(bool condition, string message)
{
    if (condition) return;
    Console.Error.WriteLine(message);
    failed++;
}

var buyer = new Actor();
var seller = new Actor();
var item = new Stock();
foreach (bool deliverThrows in new[] { false, true })
{
    var buyerAbility = new Ability(false);
    var sellerAbility = new Ability(true);
    buyer.Set<ITradeAbility>(buyerAbility);
    seller.Set<ITradeAbility>(sellerAbility);
    var session = new TradeSession(buyer, seller, _ => false);
    bool notified = false;
    session.Completed += _ => notified = true;
    var decline = new InvalidOperationException("delivery");
    var receipts = new[] { new TradeReceipt(buyer, seller, item, 20), new TradeReceipt(buyer, seller, new Stock(), 10) };
    try
    {
        session.TryBuyLot(receipts, () => deliverThrows ? throw decline : false);
        Check(false, "Expected rollback failure to be reported.");
    }
    catch (Exception e)
    {
        var inner = (e as AggregateException)?.Flatten().InnerExceptions;
        Check(inner?.Count(x => x.Message == "seller undo") == 2, "Expected both seller undo errors.");
        Check(!deliverThrows || inner?.Contains(decline) == true, "Original delivery failure was not preserved.");
    }
    Check(buyerAbility.Cash == 100 && sellerAbility.Cash == 100 && !session.Busy && !notified,
        "Rejected batch did not restore both balances or properly close the transaction.");
}

var player = new Player();
var binding = new PlayerEffectBinding(player, new ItemRuntimeContext());
var independent = new object();
player.Properties.Cash.SetModifier(independent, 3);
void RejectChange(int previous, int next) => throw new InvalidOperationException("observer");
player.Properties.Cash.Changed += RejectChange;
try { binding.Modify(new PlayerPropertyKey<int>(), 7); Check(false, "Expected observer error to propagate."); }
catch (InvalidOperationException e) when (e.Message == "observer") {}
player.Properties.Cash.Changed -= RejectChange;
binding.Release();
Check(player.Properties.Cash.Value == 13 && player.Properties.Cash.ModifierCount == 1,
      "Release leaked the modifier installed before the observer threw or removed an unrelated contribution.");

var cleanup = new PlayerEffectBinding(new Player(), new ItemRuntimeContext());
var attempts = new List<string>();
bool reject = true;
cleanup.OnRelease(() => attempts.Add("earlier"));
cleanup.OnRelease(() =>
{
    attempts.Add("later");
    if (reject) throw new InvalidOperationException("cleanup");
});
try { cleanup.Release(); Check(false, "Expected cleanup error to propagate."); }
catch (Exception e) when (e.Message == "cleanup" ||
    (e as AggregateException)?.InnerExceptions.Single().Message == "cleanup") {}
Check(attempts.SequenceEqual(new[] { "later", "earlier" }), "Failed cleanup blocked independent cleanup.");
reject = false;
cleanup.Release();
Check(attempts.SequenceEqual(new[] { "later", "earlier", "later" }), "Retry did not retain only the failed cleanup.");
Console.WriteLine(failed == 0 ? "PASS: host failure regressions." : $"FAIL: {failed} host failure regressions.");
return failed == 0 ? 0 : 1;

sealed class Actor: ComponentHost {}
sealed class Stock:IGameItem {public ItemLifecycle Lifecycle=>ItemLifecycle.Alive;}
sealed class Ability:ITradeAbility {
 private readonly bool fails;
 public Ability(bool fails){this.fails=fails;}
 public long Cash {get;private set;}=100;
 public long? Funds=>Cash;
 public long? Bid(IComponentHost s,IGameItem i,long? a)=>a;
 public bool CanSell(TradeReceipt r)=>true;
 public TradeChange Buy(TradeReceipt r){Cash-=r.Price;return new(()=>Cash+=r.Price);}
 public TradeChange Sell(TradeReceipt r){Cash+=r.Price;return new(()=>{Cash-=r.Price;if(fails)throw new InvalidOperationException("seller undo");});}
 public IEventSource<TradeReceipt> Purchased=>null;
 public IEventSource<TradeReceipt> Sold=>null;
}
