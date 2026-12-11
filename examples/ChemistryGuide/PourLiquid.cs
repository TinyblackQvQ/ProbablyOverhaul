using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class PourLiquid
{
    public static int PourUpTo100Ml(IGameItem source, IGameItem target)
    {
        int amount = LiquidTransfer.TransferAmount(source, target, 100_000);
        return amount > 0 ? LiquidTransfer.Pour(source, target, amount) : 0;
    }
}
