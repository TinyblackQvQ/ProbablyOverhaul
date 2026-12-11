using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class RetailPowerChecks
{
    internal static void Run(EventBus bus)
    {
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var contributor = new AlternatePower();
        content.Load(new ContentMod[] {new BaseGameContent(), contributor});
        foreach (int requested in new[]{13, 100})
        {
            using var vending = content.ItemFactory.Create("ps::item/vending_machine");
            vending.Get<IRetailFacility>().Install(requested);
            var source = vending.Storage.GetSlot(0).Item.Get<IItemPower>();
            if (source is not Supply || source.Available != Math.Min(requested, 67))
                throw new Exception($"Requested {requested} starting charge, got {source.Available} from the external source.");
        }
        using var retry = content.ItemFactory.Create("ps::item/vending_machine");
        contributor.RejectDraw = true;
        try { retry.Get<IRetailFacility>().Install(13); throw new Exception("Rejected power preparation installed the facility."); }
        catch (InvalidOperationException) { }
        if (!retry.Storage.GetSlot(0).IsEmpty || !retry.Storage.GetSlot(1).IsEmpty)
            throw new Exception("Rejected power preparation left a partial facility.");
        contributor.RejectDraw = false;
        retry.Get<IRetailFacility>().Install(13);
    }
    private sealed class AlternatePower : ContentMod
    {
        internal AlternatePower() : base("retail_power", "ps") { }
        internal bool RejectDraw { get; set; }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnPostRegister(BuiltInFlows.Items, w =>
                w.Items.Get(ResourceId.Parse("ps::item/energy_credit")).Extend(b => b.Set<IItemPower>(new Supply(RejectDraw))));
    }
    private sealed class Supply : IItemPower
    {
        private readonly bool reject;
        internal Supply(bool reject) => this.reject = reject;
        public int Available { get; private set; } = 67;
        public bool CanSupply(int amount) => amount >= 0 && amount <= Available;
        public bool TrySupply(int amount)
        {
            if (reject || !CanSupply(amount)) return false;
            Available -= amount;
            return true;
        }
        public int TrySupplyUpTo(int amount)
        {
            int offered = Math.Min(Math.Max(0,amount), Available);
            Available -= offered;
            return offered;
        }
    }
}
