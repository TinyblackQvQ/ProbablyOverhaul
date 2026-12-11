using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace MachinesTradeGuide;

public sealed class SimpleWorkstation : ProcessingWorkstation
{
    public const int InputSlot = 36;

    public SimpleWorkstation(WorkstationDefinition def, IItemFactory factory, TextRef ready, TextRef working)
        : base(def, factory, count: 37,
            accepts: (item, slot) => slot == 0 ? item.TryGet<IItemPower>(out _) : Modules.ContainsIndex(slot) ? item.TryGet<IMachineModule>(out _) : true,
            ready, working, observeContents: false, Modules)
    { }

    public override int PowerDraw => 4;

    public override bool ProcessOnce(ItemProcessTrigger trigger)
        => At(InputSlot) != null && Draw(PowerDraw);
}
