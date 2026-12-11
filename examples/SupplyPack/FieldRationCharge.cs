using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

namespace SupplyPack;

#region capability-contract
public interface IRationCharge : IItemComponent
{
    int ChargesLeft { get; }
    IModifiableProperty<int, int> MaxCharges { get; }
    bool TryConsume();
}
#endregion

#region component-and-state
public sealed class FieldRationCharge : ItemComponent, IRationCharge, IItemStateComponent, IItemInfoProvider
{
    private readonly TextRef remainingText;
    private readonly ModifiableProperty<int, int> maxCharges;

    public FieldRationCharge(int baseMaxCharges, TextRef remainingText)
    {
        if (baseMaxCharges <= 0) throw new ArgumentOutOfRangeException(nameof(baseMaxCharges));
        this.remainingText = remainingText;
        maxCharges = new ModifiableProperty<int, int>(
            baseMaxCharges,
            (_, current, bonus) => current + bonus,
            validate: total =>
            {
                if (total <= 0) throw new ArgumentOutOfRangeException(nameof(total));
            });
        ChargesLeft = maxCharges.Value;
    }

    public int ChargesLeft { get; private set; }
    public IModifiableProperty<int, int> MaxCharges => maxCharges;

    public bool TryConsume()
    {
        if (ChargesLeft <= 0) return false;
        ChargesLeft--;
        MarkDataChanged();
        return true;
    }

    public string StateKey => "supplypack:ration_charge";
    public int SchemaVersion => 1;

    public JObject SaveData() => new()
    {
        ["chargesLeft"] = ChargesLeft
    };

    public void ReadData(JObject data, int schemaVersion)
    {
        int saved = data.Value<int?>("chargesLeft") ?? maxCharges.Value;
        ChargesLeft = Math.Max(0, Math.Min(saved, maxCharges.Value));
    }
    #endregion

    #region info-provider
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        ItemInfo block = UI.Column(
            UI.Text(remainingText.Format(ChargesLeft, MaxCharges.Value)),
            UI.ProgressBar(ChargesLeft, MaxCharges.Value)
        ).OnlyIn(ItemInfoView.Details);

        block.Write(context.View, output);
    }
    #endregion
}

#region item-window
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
#endregion
