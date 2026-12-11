using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

namespace SupplyPack;

public sealed partial class FieldRationCharge : IItemInfoProvider
{
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        ItemInfo block = UI.Column(
            UI.Text(remainingText.Format(ChargesLeft, MaxCharges.Value)),
            UI.ProgressBar(ChargesLeft, MaxCharges.Value)
        ).OnlyIn(ItemInfoView.Details);

        block.Write(context.View, output);
    }
}
