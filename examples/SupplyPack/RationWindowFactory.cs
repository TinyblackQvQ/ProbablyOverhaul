using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

namespace SupplyPack;

public static class RationWindowFactory
{
    public static ItemWindowContent Build(
        IGameItem item,
        TextRef titleText,
        TextRef remainingText,
        TextRef consumeText,
        TextRef emptyText)
    {
        var ration = item.Get<IRationCharge>();
        WindowChanges onChanged = (mount, invalidate) =>
        {
            item.Components.InformationChanged += invalidate;
            mount.OnClose(() => item.Components.InformationChanged -= invalidate);
        };

        var status = new WindowValue<string>(
            () => ration.ChargesLeft > 0
                ? remainingText.Format(ration.ChargesLeft, ration.MaxCharges.Value)
                : emptyText.Value,
            onChanged);
        var canConsume = new WindowValue<bool>(() => ration.ChargesLeft > 0, onChanged);

        var layout = WindowUI.Column(
            gap: 6,
            WindowUI.Text(titleText.Value, size: 14),
            WindowUI.ReactiveText(status, (_, text) => text, size: 12),
            WindowUI.Button(consumeText.Value, onClick: () => ration.TryConsume(), enabled: canConsume)
        ).WithStyle(new ProbablyOverhaul.Presentation.WindowStyle(padding: 8, minWidth: 180));

        return new ItemPanelWindow(layout);
    }
}
